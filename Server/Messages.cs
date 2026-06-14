using System.Text.Json;
using System.Text.Json.Serialization;
using CardGame.Models;

namespace CardGame.Messages
{
    // ─── Base message ───
    public class WsMessage
    {
        [JsonPropertyName("type")]
        public string Type { get; set; } = "";
    }

    // ─── CLIENT → SERVER ───
    public class CreateRoomMsg : WsMessage    // type: "create_room"
    {
        public string PlayerName { get; set; } = "";
        public string RoomName { get; set; } = "";
        public bool BettingEnabled { get; set; } = false;
        public int BetAmount { get; set; } = 0;
    }

    public class JoinRoomMsg : WsMessage     // type: "join_room"
    {
        public string PlayerName { get; set; } = "";
        public string RoomId { get; set; } = "";
    }

    public class SelectCardMsg : WsMessage   // type: "select_card"
    {
        public string PlayerId { get; set; } = "";
        public string RoomId { get; set; } = "";
        public int SuitIndex { get; set; }    // 0-3
        public int RankIndex { get; set; }    // 0-12 (2-A)
        public bool Random { get; set; } = false;
    }

    public class AskQuestionMsg : WsMessage  // type: "ask_question"
    {
        public string PlayerId { get; set; } = "";
        public string RoomId { get; set; } = "";
        public int QuestionId { get; set; }
    }

    public class AnswerQuestionMsg : WsMessage // type: "answer_question"
    {
        public string PlayerId { get; set; } = "";
        public string RoomId { get; set; } = "";
        public bool Answer { get; set; }
        public bool UseLie { get; set; } = false;
    }

    public class GuessCardMsg : WsMessage    // type: "guess_card"
    {
        public string PlayerId { get; set; } = "";
        public string RoomId { get; set; } = "";
        public int SuitIndex { get; set; }
        public int RankIndex { get; set; }
    }

    public class ReadyMsg : WsMessage        // type: "ready"
    {
        public string PlayerId { get; set; } = "";
        public string RoomId { get; set; } = "";
    }

    public class RematchMsg : WsMessage      // type: "rematch"
    {
        public string PlayerId { get; set; } = "";
        public string RoomId { get; set; } = "";
    }

    public class ListRoomsMsg : WsMessage    // type: "list_rooms"
    { }

    // ─── SERVER → CLIENT ───
    public class RoomCreatedMsg : WsMessage  // type: "room_created"
    {
        public RoomDto Room { get; set; } = new();
        public string YourPlayerId { get; set; } = "";
    }

    public class JoinedRoomMsg : WsMessage   // type: "joined_room"
    {
        public RoomDto Room { get; set; } = new();
        public string YourPlayerId { get; set; } = "";
    }

    public class RoomStateMsg : WsMessage    // type: "room_state"
    {
        public RoomDto Room { get; set; } = new();
        public string YourPlayerId { get; set; } = "";
    }

    public class ErrorMsg : WsMessage        // type: "error"
    {
        public string Message { get; set; } = "";
    }

    public class RoomsListMsg : WsMessage    // type: "rooms_list"
    {
        public List<RoomSummary> Rooms { get; set; } = new();
    }

    public class QuestionAskedMsg : WsMessage // type: "question_asked"
    {
        public int QuestionId { get; set; }
        public string QuestionText { get; set; } = "";
        public string AskerName { get; set; } = "";
        public string AskerId { get; set; } = "";
        // Only sent to the TARGET player
    }

    public class QuestionAnsweredMsg : WsMessage // type: "question_answered"
    {
        public QAEntry Entry { get; set; } = new();
        public bool LieAvailable { get; set; }   // for the answerer
        public bool YourTurn { get; set; }
        public string YourPlayerId { get; set; } = "";
    }

    public class GameOverMsg : WsMessage     // type: "game_over"
    {
        public string WinnerId { get; set; } = "";
        public string WinnerName { get; set; } = "";
        public bool GuessCorrect { get; set; }
        public Card? GuessedCard { get; set; }
        public Card? ActualCard { get; set; }   // opponent's secret revealed
        public int ChipsWon { get; set; }
        public string YourPlayerId { get; set; } = "";
        public List<QAEntry> QALog { get; set; } = new();
        public List<PlayerChipsDto> PlayerChips { get; set; } = new();
    }

    public class CardSelectedConfirm : WsMessage // type: "card_selected"
    {
        public string PlayerId { get; set; } = "";
        public bool BothReady { get; set; }
    }

    // ─── DTOs ───
    public class PlayerDto
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public PlayerStatus Status { get; set; }
        public bool LieUsed { get; set; }
        public int Chips { get; set; }
        public int CurrentBet { get; set; }
        public bool HasCard { get; set; }  // hides actual card
    }

    public class RoomDto
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public RoomPhase Phase { get; set; }
        public bool BettingEnabled { get; set; }
        public int BetAmount { get; set; }
        public List<PlayerDto> Players { get; set; } = new();
        public List<QAEntry> QALog { get; set; } = new();
        public int TurnIndex { get; set; }
        public string CurrentTurnPlayerId { get; set; } = "";
        public Dictionary<string, int> QuestionsAsked { get; set; } = new();
        public int MaxQuestionsPerPlayer { get; set; }
        public List<PredefinedQuestion> Questions { get; set; } = new();
    }

    public class RoomSummary
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public int PlayerCount { get; set; }
        public bool BettingEnabled { get; set; }
        public int BetAmount { get; set; }
        public string Phase { get; set; } = "";
    }

    public class PlayerChipsDto
    {
        public string PlayerId { get; set; } = "";
        public string PlayerName { get; set; } = "";
        public int Chips { get; set; }
    }

    public class OpponentDisconnectedMsg : WsMessage  // type: "opponent_disconnected"
    {
        public string OpponentName { get; set; } = "";
    }

    public class LeaveRoomMsg : WsMessage  // type: "leave_room"
    {
        public string PlayerId { get; set; } = "";
        public string RoomId { get; set; } = "";
    }
}
