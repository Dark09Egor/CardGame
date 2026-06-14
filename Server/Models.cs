using System.Text.Json;
using System.Text.Json.Serialization;

namespace CardGame.Models
{
    // ───────────────── CARD ─────────────────
    public enum Suit { Spades, Hearts, Diamonds, Clubs }
    public enum Rank
    {
        Two = 2, Three, Four, Five, Six, Seven, Eight, Nine, Ten,
        Jack = 11, Queen = 12, King = 13, Ace = 14
    }

    public class Card
    {
        public Suit Suit { get; set; }
        public Rank Rank { get; set; }

        public string SuitSymbol => Suit switch
        {
            Suit.Spades   => "♠",
            Suit.Hearts   => "♥",
            Suit.Diamonds => "♦",
            Suit.Clubs    => "♣",
            _ => "?"
        };

        public string RankName => Rank switch
        {
            Rank.Jack  => "J",
            Rank.Queen => "Q",
            Rank.King  => "K",
            Rank.Ace   => "A",
            _          => ((int)Rank).ToString()
        };

        public bool IsRed => Suit == Suit.Hearts || Suit == Suit.Diamonds;

        public string DisplayName => $"{RankName}{SuitSymbol}";

        public static List<Card> GetFullDeck()
        {
            var deck = new List<Card>();
            foreach (Suit s in Enum.GetValues<Suit>())
                foreach (Rank r in Enum.GetValues<Rank>())
                    deck.Add(new Card { Suit = s, Rank = r });
            return deck;
        }
    }

    // ───────────────── PLAYER ─────────────────
    public enum PlayerStatus { Lobby, Ready, Playing, Disconnected }

    public class Player
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Name { get; set; } = "";
        public PlayerStatus Status { get; set; } = PlayerStatus.Lobby;

        // The card this player has CHOSEN (hidden from opponent)
        public Card? SecretCard { get; set; }

        // Has this player used their one lie?
        public bool LieUsed { get; set; } = false;

        // Chips / balance for betting
        public int Chips { get; set; } = 1000;

        // The player's bet in current game
        public int CurrentBet { get; set; } = 0;

        // WebSocket connection is managed externally
        [JsonIgnore]
        public System.Net.WebSockets.WebSocket? Socket { get; set; }
    }

    // ───────────────── QUESTION ─────────────────
    public class PredefinedQuestion
    {
        public int Id { get; set; }
        public string Text { get; set; } = "";
        public string Category { get; set; } = "";
    }

    // ───────────────── ROOM ─────────────────
    public enum RoomPhase
    {
        WaitingForPlayers,
        BettingPhase,
        CardSelection,
        QuestionRound,
        Guessing,
        GameOver
    }

    public class QAEntry
    {
        public string AskerId { get; set; } = "";
        public string AskerName { get; set; } = "";
        public string TargetId { get; set; } = "";
        public int QuestionId { get; set; }
        public string QuestionText { get; set; } = "";
        public bool Answer { get; set; }          // true = Yes, false = No
        public bool WasLie { get; set; } = false;
        public bool Answered { get; set; } = false; // true = answer has been given
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }

    public class Room
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N")[..6].ToUpper();
        public string Name { get; set; } = "";
        public bool BettingEnabled { get; set; } = false;
        public int BetAmount { get; set; } = 0;

        public RoomPhase Phase { get; set; } = RoomPhase.WaitingForPlayers;

        public List<Player> Players { get; set; } = new();

        // Questions history this round
        public List<QAEntry> QALog { get; set; } = new();

        // Whose turn to ask (index 0 or 1)
        public int TurnIndex { get; set; } = 0;

        // Number of questions asked this round per player
        public Dictionary<string, int> QuestionsAsked { get; set; } = new();

        // Max questions per player per round
        public int MaxQuestionsPerPlayer { get; set; } = 5;

        // Round results
        public string? WinnerId { get; set; }
        public string? WinnerName { get; set; }
        public string? GuesserId { get; set; }  // who made the final guess
        public Card? GuessedCard { get; set; }
        public bool GuessCorrect { get; set; }

        public Player? GetPlayer(string id) => Players.FirstOrDefault(p => p.Id == id);
        public Player? Opponent(string id) => Players.FirstOrDefault(p => p.Id != id);

        public bool BothReady => Players.Count == 2 &&
                                  Players.All(p => p.Status == PlayerStatus.Ready);

        public bool BothCardsSelected => Players.Count == 2 &&
                                          Players.All(p => p.SecretCard != null);

        public string CurrentTurnPlayerId =>
            Players.Count > TurnIndex ? Players[TurnIndex].Id : "";
    }
}
