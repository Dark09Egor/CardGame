using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using CardGame.Messages;
using CardGame.Models;
using CardGame.Services;

namespace CardGame.Handlers
{
    public class WsConnectionInfo
    {
        public string PlayerId { get; set; } = "";
        public string RoomId { get; set; } = "";
        public WebSocket Socket { get; set; } = null!;
    }

    public class WebSocketHandler
    {
        private readonly GameService _game;
        private readonly ILogger<WebSocketHandler> _logger;

        // All active connections
        private readonly ConcurrentDictionary<string, WsConnectionInfo> _connections = new();

        private static readonly JsonSerializerOptions _jsonOpts = new()
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
        };

        public WebSocketHandler(GameService game, ILogger<WebSocketHandler> logger)
        {
            _game = game;
            _logger = logger;
        }

        public async Task HandleAsync(WebSocket ws, HttpContext ctx)
        {
            var connId = Guid.NewGuid().ToString();
            var conn = new WsConnectionInfo { Socket = ws };
            _connections[connId] = conn;

            _logger.LogInformation("WS connected: {connId}", connId);

            try
            {
                var buffer = new byte[4096];
                while (ws.State == WebSocketState.Open)
                {
                    var result = await ws.ReceiveAsync(buffer, CancellationToken.None);
                    if (result.MessageType == WebSocketMessageType.Close)
                        break;
                    if (result.MessageType == WebSocketMessageType.Text)
                    {
                        var json = Encoding.UTF8.GetString(buffer, 0, result.Count);
                        await ProcessMessage(connId, conn, json);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "WS error on {connId}", connId);
            }
            finally
            {
                _connections.TryRemove(connId, out _);
                if (!string.IsNullOrEmpty(conn.RoomId))
                {
                    var room = _game.GetRoom(conn.RoomId);
                    if (room != null)
                    {
                        var player = room.GetPlayer(conn.PlayerId);
                        string disconnectedName = player?.Name ?? "Соперник";
                        if (player != null) player.Status = PlayerStatus.Disconnected;

                        // Notify remaining players that opponent disconnected
                        foreach (var connKv in _connections.Values.Where(c => c.RoomId == conn.RoomId))
                        {
                            await SendToSocket(connKv.Socket, new OpponentDisconnectedMsg
                            {
                                Type = "opponent_disconnected",
                                OpponentName = disconnectedName
                            });
                        }
                    }
                }
                _logger.LogInformation("WS disconnected: {connId}", connId);
            }
        }

        private async Task ProcessMessage(string connId, WsConnectionInfo conn, string json)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var type = doc.RootElement.GetProperty("type").GetString() ?? "";

                switch (type)
                {
                    case "list_rooms":
                        await SendToConn(connId, new RoomsListMsg
                        {
                            Type = "rooms_list",
                            Rooms = _game.GetOpenRooms()
                        });
                        break;

                    case "create_room":
                        {
                            var msg = Deserialize<CreateRoomMsg>(json);
                            var room = _game.CreateRoom(
                                msg.PlayerName, msg.RoomName,
                                msg.BettingEnabled, msg.BetAmount,
                                out var creator);
                            conn.PlayerId = creator.Id;
                            conn.RoomId = room.Id;
                            creator.Socket = conn.Socket;
                            await SendToConn(connId, new RoomCreatedMsg
                            {
                                Type = "room_created",
                                Room = _game.BuildRoomDto(room),
                                YourPlayerId = creator.Id
                            });
                            break;
                        }

                    case "join_room":
                        {
                            var msg = Deserialize<JoinRoomMsg>(json);
                            var (room, player, error) = _game.JoinRoom(msg.RoomId, msg.PlayerName);
                            if (error != null)
                            {
                                await SendError(connId, error);
                                return;
                            }
                            conn.PlayerId = player!.Id;
                            conn.RoomId = room!.Id;
                            player.Socket = conn.Socket;
                            await SendToConn(connId, new JoinedRoomMsg
                            {
                                Type = "joined_room",
                                Room = _game.BuildRoomDto(room),
                                YourPlayerId = player.Id
                            });
                            // Notify host
                            await BroadcastRoomState(room.Id, player.Id);
                            break;
                        }

                    case "ready":
                        {
                            var msg = Deserialize<ReadyMsg>(json);
                            var error = _game.SetPlayerReady(msg.RoomId, msg.PlayerId);
                            if (error != null) { await SendError(connId, error); return; }
                            await BroadcastRoomState(msg.RoomId, "");
                            break;
                        }

                    case "select_card":
                        {
                            var msg = Deserialize<SelectCardMsg>(json);
                            var error = _game.SelectCard(msg.RoomId, msg.PlayerId,
                                msg.SuitIndex, msg.RankIndex, msg.Random);
                            if (error != null) { await SendError(connId, error); return; }

                            var room = _game.GetRoom(msg.RoomId)!;
                            // Confirm to the selector
                            await SendToConn(connId, new CardSelectedConfirm
                            {
                                Type = "card_selected",
                                PlayerId = msg.PlayerId,
                                BothReady = room.BothCardsSelected
                            });
                            // Broadcast state (without revealing cards)
                            await BroadcastRoomState(msg.RoomId, "");
                            break;
                        }

                    case "ask_question":
                        {
                            var msg = Deserialize<AskQuestionMsg>(json);
                            var (entry, error, _) = _game.AskQuestion(msg.RoomId, msg.PlayerId, msg.QuestionId);
                            if (error != null) { await SendError(connId, error); return; }

                            var room = _game.GetRoom(msg.RoomId)!;
                            var target = room.Opponent(msg.PlayerId)!;
                            var targetConnId = FindConnId(target.Id, msg.RoomId);

                            if (targetConnId != null)
                            {
                                await SendToConn(targetConnId, new QuestionAskedMsg
                                {
                                    Type = "question_asked",
                                    QuestionId = entry!.QuestionId,
                                    QuestionText = entry.QuestionText,
                                    AskerName = entry.AskerName,
                                    AskerId = entry.AskerId
                                });
                            }

                            // Tell everyone that a question is pending
                            await BroadcastRoomState(msg.RoomId, "");
                            break;
                        }

                    case "answer_question":
                        {
                            var msg = Deserialize<AnswerQuestionMsg>(json);
                            var (entry, error) = _game.AnswerQuestion(
                                msg.RoomId, msg.PlayerId, msg.Answer, msg.UseLie);
                            if (error != null) { await SendError(connId, error); return; }

                            var room = _game.GetRoom(msg.RoomId)!;
                            var answerer = room.GetPlayer(msg.PlayerId)!;

                            // Broadcast updated Q&A log and turn info
                            foreach (var connKv in _connections.Values
                                .Where(c => c.RoomId == msg.RoomId))
                            {
                                await SendToSocket(connKv.Socket, new QuestionAnsweredMsg
                                {
                                    Type = "question_answered",
                                    Entry = entry!,
                                    LieAvailable = !answerer.LieUsed,
                                    YourTurn = room.CurrentTurnPlayerId == connKv.PlayerId,
                                    YourPlayerId = connKv.PlayerId
                                });
                            }

                            await BroadcastRoomState(msg.RoomId, "");
                            break;
                        }

                    case "guess_card":
                        {
                            var msg = Deserialize<GuessCardMsg>(json);
                            var (gameOver, error) = _game.MakeGuess(
                                msg.RoomId, msg.PlayerId, msg.SuitIndex, msg.RankIndex, msg.PlayerId);
                            if (error != null) { await SendError(connId, error); return; }

                            // Send game over to each player with personalized data
                            var room = _game.GetRoom(msg.RoomId)!;
                            foreach (var connKv in _connections.Values
                                .Where(c => c.RoomId == msg.RoomId))
                            {
                                var personalMsg = CloneGameOver(gameOver!, connKv.PlayerId);
                                await SendToSocket(connKv.Socket, personalMsg);
                            }
                            break;
                        }

                    case "rematch":
                        {
                            var msg = Deserialize<RematchMsg>(json);
                            var (room, error) = _game.Rematch(msg.RoomId, msg.PlayerId);
                            if (error != null) { await SendError(connId, error); return; }
                            await BroadcastRoomState(msg.RoomId, "");
                            break;
                        }

                    case "leave_room":
                        {
                            var msg = Deserialize<LeaveRoomMsg>(json);
                            var room = _game.GetRoom(msg.RoomId);
                            if (room != null)
                            {
                                var player = room.GetPlayer(msg.PlayerId);
                                string leftName = player?.Name ?? "Соперник";
                                if (player != null) player.Status = PlayerStatus.Disconnected;

                                // Notify remaining players
                                foreach (var connKv in _connections.Values
                                    .Where(c => c.RoomId == msg.RoomId && c.PlayerId != msg.PlayerId))
                                {
                                    await SendToSocket(connKv.Socket, new OpponentDisconnectedMsg
                                    {
                                        Type = "opponent_disconnected",
                                        OpponentName = leftName
                                    });
                                }
                            }
                            conn.RoomId = "";
                            conn.PlayerId = "";
                            break;
                        }

                    default:
                        _logger.LogWarning("Unknown message type: {type}", type);
                        break;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing message: {json}", json);
                await SendError(connId, "Внутренняя ошибка сервера");
            }
        }

        // ─── Helpers ───

        private GameOverMsg CloneGameOver(GameOverMsg src, string forPlayerId)
        {
            return new GameOverMsg
            {
                Type = "game_over",
                WinnerId = src.WinnerId,
                WinnerName = src.WinnerName,
                GuessCorrect = src.GuessCorrect,
                GuessedCard = src.GuessedCard,
                ActualCard = src.ActualCard,
                ChipsWon = src.ChipsWon,
                YourPlayerId = forPlayerId,
                QALog = src.QALog,
                PlayerChips = src.PlayerChips
            };
        }

        private async Task BroadcastRoomState(string roomId, string excludePlayerId)
        {
            var room = _game.GetRoom(roomId);
            if (room == null) return;

            foreach (var connKv in _connections.Values.Where(c => c.RoomId == roomId))
            {
                var msg = new RoomStateMsg
                {
                    Type = "room_state",
                    Room = _game.BuildRoomDto(room),
                    YourPlayerId = connKv.PlayerId
                };
                await SendToSocket(connKv.Socket, msg);
            }
        }

        private string? FindConnId(string playerId, string roomId)
        {
            return _connections
                .FirstOrDefault(kv => kv.Value.PlayerId == playerId && kv.Value.RoomId == roomId)
                .Key;
        }

        private async Task SendToConn(string connId, object msg)
        {
            if (_connections.TryGetValue(connId, out var conn))
                await SendToSocket(conn.Socket, msg);
        }

        private async Task SendToSocket(WebSocket ws, object msg)
        {
            if (ws.State != WebSocketState.Open) return;
            var json = JsonSerializer.Serialize(msg, _jsonOpts);
            var bytes = Encoding.UTF8.GetBytes(json);
            await ws.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);
        }

        private async Task SendError(string connId, string message)
        {
            await SendToConn(connId, new ErrorMsg { Type = "error", Message = message });
        }

        private T Deserialize<T>(string json)
        {
            return JsonSerializer.Deserialize<T>(json, _jsonOpts)!;
        }
    }
}
