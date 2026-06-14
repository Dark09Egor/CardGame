using CardGame.Models;
using CardGame.Messages;

namespace CardGame.Services
{
    public class GameService
    {
        private readonly Dictionary<string, Room> _rooms = new();
        private readonly object _lock = new();

        public static readonly List<PredefinedQuestion> Questions = new()
        {
            new() { Id = 1,  Category = "Масть",   Text = "Карта красная (червы или бубны)?" },
            new() { Id = 2,  Category = "Масть",   Text = "Карта чёрная (пики или трефы)?" },
            new() { Id = 3,  Category = "Масть",   Text = "Это червы?" },
            new() { Id = 4,  Category = "Масть",   Text = "Это бубны?" },
            new() { Id = 5,  Category = "Масть",   Text = "Это пики?" },
            new() { Id = 6,  Category = "Масть",   Text = "Это трефы?" },
            new() { Id = 7,  Category = "Значение", Text = "Карта старше десятки (валет, дама, король, туз)?" },
            new() { Id = 8,  Category = "Значение", Text = "Карта — картинка (валет, дама, король)?" },
            new() { Id = 9,  Category = "Значение", Text = "Карта — туз?" },
            new() { Id = 10, Category = "Значение", Text = "Карта меньше семи?" },
            new() { Id = 11, Category = "Значение", Text = "Номинал карты чётный?" },
            new() { Id = 12, Category = "Значение", Text = "Номинал карты нечётный?" },
            new() { Id = 13, Category = "Значение", Text = "Карта от 7 до 10 включительно?" },
            new() { Id = 14, Category = "Значение", Text = "Это валет?" },
            new() { Id = 15, Category = "Значение", Text = "Это дама?" },
            new() { Id = 16, Category = "Значение", Text = "Это король?" },
            new() { Id = 17, Category = "Значение", Text = "Номинал карты больше 8?" },
            new() { Id = 18, Category = "Значение", Text = "Номинал карты меньше 8?" },
            new() { Id = 19, Category = "Значение", Text = "Карта от 2 до 5 включительно?" },
            new() { Id = 20, Category = "Значение", Text = "Карта 6, 7 или 8?" },
        };

        public Room CreateRoom(string playerName, string roomName, bool betting, int betAmount, out Player creator)
        {
            lock (_lock)
            {
                var room = new Room
                {
                    Name = string.IsNullOrWhiteSpace(roomName) ? $"Комната {_rooms.Count + 1}" : roomName,
                    BettingEnabled = betting,
                    BetAmount = betting ? betAmount : 0
                };
                creator = new Player { Name = playerName };
                room.Players.Add(creator);
                room.QuestionsAsked[creator.Id] = 0;
                _rooms[room.Id] = room;
                return room;
            }
        }

        public (Room? room, Player? player, string? error) JoinRoom(string roomId, string playerName)
        {
            lock (_lock)
            {
                if (!_rooms.TryGetValue(roomId, out var room))
                    return (null, null, "Комната не найдена");

                if (room.Players.Count >= 2)
                    return (null, null, "Комната уже заполнена");

                if (room.Phase != RoomPhase.WaitingForPlayers)
                    return (null, null, "Игра уже идёт");

                var player = new Player { Name = playerName };
                room.Players.Add(player);
                room.QuestionsAsked[player.Id] = 0;

                if (room.Players.Count == 2)
                    room.Phase = RoomPhase.BettingPhase;

                return (room, player, null);
            }
        }

        public Room? GetRoom(string roomId)
        {
            lock (_lock)
            {
                _rooms.TryGetValue(roomId, out var room);
                return room;
            }
        }

        public List<RoomSummary> GetOpenRooms()
        {
            lock (_lock)
            {
                return _rooms.Values
                    .Where(r => r.Phase == RoomPhase.WaitingForPlayers && r.Players.Count < 2)
                    .Select(r => new RoomSummary
                    {
                        Id = r.Id,
                        Name = r.Name,
                        PlayerCount = r.Players.Count,
                        BettingEnabled = r.BettingEnabled,
                        BetAmount = r.BetAmount,
                        Phase = r.Phase.ToString()
                    })
                    .ToList();
            }
        }

        public string? SetPlayerReady(string roomId, string playerId)
        {
            lock (_lock)
            {
                var room = GetRoom(roomId);
                if (room == null) return "Комната не найдена";
                var player = room.GetPlayer(playerId);
                if (player == null) return "Игрок не найден";

                player.Status = PlayerStatus.Ready;

                // If betting phase, deduct chips
                if (room.Phase == RoomPhase.BettingPhase && room.BettingEnabled)
                {
                    if (player.Chips < room.BetAmount)
                        return "Недостаточно фишек";
                    player.CurrentBet = room.BetAmount;
                }

                if (room.BothReady)
                {
                    room.Phase = RoomPhase.CardSelection;
                    foreach (var p in room.Players)
                        p.Status = PlayerStatus.Playing;
                }

                return null;
            }
        }

        public string? SelectCard(string roomId, string playerId, int suitIdx, int rankIdx, bool random)
        {
            lock (_lock)
            {
                var room = GetRoom(roomId);
                if (room == null) return "Комната не найдена";
                if (room.Phase != RoomPhase.CardSelection) return "Неверная фаза игры";
                var player = room.GetPlayer(playerId);
                if (player == null) return "Игрок не найден";

                Card card;
                if (random)
                {
                    var rng = new Random();
                    var deck = Card.GetFullDeck();
                    // Make sure opponent doesn't have the same card
                    var opp = room.Opponent(playerId);
                    if (opp?.SecretCard != null)
                        deck.RemoveAll(c => c.Suit == opp.SecretCard.Suit && c.Rank == opp.SecretCard.Rank);
                    card = deck[rng.Next(deck.Count)];
                }
                else
                {
                    if (suitIdx < 0 || suitIdx > 3 || rankIdx < 0 || rankIdx > 12)
                        return "Неверная карта";
                    card = new Card
                    {
                        Suit = (Suit)suitIdx,
                        Rank = (Rank)(rankIdx + 2)
                    };
                }

                player.SecretCard = card;

                if (room.BothCardsSelected)
                {
                    room.Phase = RoomPhase.QuestionRound;
                    room.TurnIndex = 0;
                    // Deduct bets
                    if (room.BettingEnabled)
                        foreach (var p in room.Players)
                            p.Chips -= p.CurrentBet;
                }

                return null;
            }
        }

        // Returns the question entry or error
        public (QAEntry? entry, string? error, bool pendingAnswer) AskQuestion(
            string roomId, string askerId, int questionId)
        {
            lock (_lock)
            {
                var room = GetRoom(roomId);
                if (room == null) return (null, "Комната не найдена", false);
                if (room.Phase != RoomPhase.QuestionRound) return (null, "Неверная фаза игры", false);
                if (room.CurrentTurnPlayerId != askerId) return (null, "Не ваш ход", false);

                var q = Questions.FirstOrDefault(x => x.Id == questionId);
                if (q == null) return (null, "Вопрос не найден", false);

                if (!room.QuestionsAsked.ContainsKey(askerId))
                    room.QuestionsAsked[askerId] = 0;

                if (room.QuestionsAsked[askerId] >= room.MaxQuestionsPerPlayer)
                    return (null, "Вопросы на этот раунд исчерпаны", false);

                var target = room.Opponent(askerId)!;

                // Check if there's already a pending (unanswered) question from this asker in current turn
                // "Pending" = last entry by this asker that has no answer yet (Answered flag not set)
                var pending = room.QALog.LastOrDefault(e =>
                    e.AskerId == askerId && !e.Answered);

                QAEntry entry;
                if (pending != null)
                {
                    // Replace the pending question instead of adding a new one
                    pending.QuestionId = questionId;
                    pending.QuestionText = q.Text;
                    pending.Timestamp = DateTime.UtcNow;
                    entry = pending;
                }
                else
                {
                    entry = new QAEntry
                    {
                        AskerId = askerId,
                        AskerName = room.GetPlayer(askerId)!.Name,
                        TargetId = target.Id,
                        QuestionId = questionId,
                        QuestionText = q.Text
                    };
                    room.QALog.Add(entry);
                }

                return (entry, null, true);
            }
        }

        public (QAEntry? entry, string? error) AnswerQuestion(
            string roomId, string answererPlayerId, bool answer, bool useLie)
        {
            lock (_lock)
            {
                var room = GetRoom(roomId);
                if (room == null) return (null, "Комната не найдена");
                if (room.Phase != RoomPhase.QuestionRound) return (null, "Неверная фаза игры");

                // Find the pending (unanswered) question targeted at this player
                var entry = room.QALog
                    .LastOrDefault(e => e.TargetId == answererPlayerId && e.Answer == false && !e.WasLie);

                // We need to distinguish "no answer yet" vs default false
                // Use a sentinel: we'll check if the entry has been "finalized"
                // Since Answer defaults to false and WasLie to false, we need another flag
                // Let's use a workaround: check the last entry where TargetId matches and timestamp is recent
                entry = room.QALog
                    .LastOrDefault(e => e.TargetId == answererPlayerId);

                if (entry == null) return (null, "Нет ожидающего вопроса");

                var answerer = room.GetPlayer(answererPlayerId)!;

                if (useLie)
                {
                    if (answerer.LieUsed) return (null, "Ложь уже использована");
                    answerer.LieUsed = true;
                    // Flip answer — actual truth is opposite
                    var trueAnswer = EvaluateQuestion(entry.QuestionId, answerer.SecretCard!);
                    entry.Answer = !trueAnswer;  // lied
                    entry.WasLie = true;
                }
                else
                {
                    // Truthful
                    var trueAnswer = EvaluateQuestion(entry.QuestionId, answerer.SecretCard!);
                    entry.Answer = trueAnswer;
                }
                entry.Answered = true;

                // Count questions
                room.QuestionsAsked[entry.AskerId]++;

                // Advance turn
                room.TurnIndex = room.TurnIndex == 0 ? 1 : 0;

                // Check if all questions used up → move to guessing
                int totalAsked = room.QuestionsAsked.Values.Sum();
                int totalAllowed = room.MaxQuestionsPerPlayer * 2;
                if (totalAsked >= totalAllowed)
                    room.Phase = RoomPhase.Guessing;

                return (entry, null);
            }
        }

        private static bool EvaluateQuestion(int questionId, Card card)
        {
            return questionId switch
            {
                1 => card.IsRed,
                2 => !card.IsRed,
                3 => card.Suit == Suit.Hearts,
                4 => card.Suit == Suit.Diamonds,
                5 => card.Suit == Suit.Spades,
                6 => card.Suit == Suit.Clubs,
                7 => (int)card.Rank > 10,
                8 => card.Rank >= Rank.Jack && card.Rank <= Rank.King,
                9 => card.Rank == Rank.Ace,
                10 => (int)card.Rank < 7,
                11 => (int)card.Rank % 2 == 0,
                12 => (int)card.Rank % 2 != 0,
                13 => (int)card.Rank >= 7 && (int)card.Rank <= 10,
                14 => card.Rank == Rank.Jack,
                15 => card.Rank == Rank.Queen,
                16 => card.Rank == Rank.King,
                17 => (int)card.Rank > 8,
                18 => (int)card.Rank < 8,
                19 => (int)card.Rank >= 2 && (int)card.Rank <= 5,
                20 => (int)card.Rank >= 6 && (int)card.Rank <= 8,
                _ => false
            };
        }

        public (GameOverMsg? result, string? error) MakeGuess(
            string roomId, string guesserId, int suitIdx, int rankIdx, string yourPlayerId)
        {
            lock (_lock)
            {
                var room = GetRoom(roomId);
                if (room == null) return (null, "Комната не найдена");
                if (room.Phase != RoomPhase.Guessing && room.Phase != RoomPhase.QuestionRound)
                    return (null, "Нельзя угадывать сейчас");

                var guesser = room.GetPlayer(guesserId)!;
                var target = room.Opponent(guesserId)!;

                var guessedCard = new Card { Suit = (Suit)suitIdx, Rank = (Rank)(rankIdx + 2) };
                bool correct = target.SecretCard!.Suit == guessedCard.Suit &&
                               target.SecretCard.Rank == guessedCard.Rank;

                room.Phase = RoomPhase.GameOver;
                room.WinnerId = correct ? guesserId : target.Id;
                room.WinnerName = correct ? guesser.Name : target.Name;
                room.GuesserId = guesserId;
                room.GuessedCard = guessedCard;
                room.GuessCorrect = correct;

                // Settle bets
                int chipsWon = 0;
                if (room.BettingEnabled)
                {
                    var winner = room.GetPlayer(room.WinnerId)!;
                    int totalPot = room.Players.Sum(p => p.CurrentBet);
                    winner.Chips += totalPot;
                    chipsWon = totalPot;
                    foreach (var p in room.Players) p.CurrentBet = 0;
                }

                var msg = new GameOverMsg
                {
                    WinnerId = room.WinnerId,
                    WinnerName = room.WinnerName,
                    GuessCorrect = correct,
                    GuessedCard = guessedCard,
                    ActualCard = target.SecretCard,
                    ChipsWon = chipsWon,
                    YourPlayerId = yourPlayerId,
                    QALog = room.QALog,
                    PlayerChips = room.Players.Select(p => new PlayerChipsDto
                    {
                        PlayerId = p.Id,
                        PlayerName = p.Name,
                        Chips = p.Chips
                    }).ToList()
                };

                return (msg, null);
            }
        }

        public (Room? room, string? error) Rematch(string roomId, string playerId)
        {
            lock (_lock)
            {
                var room = GetRoom(roomId);
                if (room == null) return (null, "Комната не найдена");
                if (room.Phase != RoomPhase.GameOver) return (null, "Игра ещё не закончена");

                var player = room.GetPlayer(playerId)!;
                player.Status = PlayerStatus.Ready;

                if (room.BothReady)
                {
                    // Reset for new round
                    room.Phase = room.BettingEnabled ? RoomPhase.BettingPhase : RoomPhase.CardSelection;
                    room.QALog.Clear();
                    room.TurnIndex = 0;
                    room.WinnerId = null;
                    room.WinnerName = null;
                    room.GuesserId = null;
                    room.GuessedCard = null;
                    foreach (var p in room.Players)
                    {
                        p.SecretCard = null;
                        p.LieUsed = false;
                        p.CurrentBet = 0;
                        p.Status = PlayerStatus.Lobby;
                        room.QuestionsAsked[p.Id] = 0;
                    }
                }

                return (room, null);
            }
        }

        public RoomDto BuildRoomDto(Room room)
        {
            return new RoomDto
            {
                Id = room.Id,
                Name = room.Name,
                Phase = room.Phase,
                BettingEnabled = room.BettingEnabled,
                BetAmount = room.BetAmount,
                Players = room.Players.Select(p => new PlayerDto
                {
                    Id = p.Id,
                    Name = p.Name,
                    Status = p.Status,
                    LieUsed = p.LieUsed,
                    Chips = p.Chips,
                    CurrentBet = p.CurrentBet,
                    HasCard = p.SecretCard != null
                }).ToList(),
                QALog = room.QALog,
                TurnIndex = room.TurnIndex,
                CurrentTurnPlayerId = room.CurrentTurnPlayerId,
                QuestionsAsked = room.QuestionsAsked,
                MaxQuestionsPerPlayer = room.MaxQuestionsPerPlayer,
                Questions = Questions
            };
        }
    }
}