using CounterStrikeSharp.API;
using Newtonsoft.Json;

namespace SAC.Services
{
    /// <summary>
    /// Участник закрытой сети доверенных игроков SACnet.
    /// </summary>
    public class SACnetMember
    {
        [JsonProperty("steam_id")]
        public ulong SteamId { get; set; }

        [JsonProperty("username")]
        public string Username { get; set; } = string.Empty;

        [JsonProperty("joined_at")]
        public DateTime JoinedAt { get; set; }

        [JsonProperty("is_banned")]
        public bool IsBanned { get; set; }

        [JsonProperty("banned_at")]
        public DateTime? BannedAt { get; set; }

        [JsonProperty("ban_reason")]
        public string? BanReason { get; set; }

        [JsonProperty("hours_played")]
        public double HoursPlayed { get; set; }

        [JsonProperty("region")]
        public string Region { get; set; } = "unknown";
    }

    /// <summary>
    /// Реестр участников SACnet — закрытой сети доверенных игроков.
    /// Хранится в файле sacnet_members.json.
    /// </summary>
    public class SACnetRegistry
    {
        private readonly string _filePath;
        private readonly ChatService _chatService;
        private Dictionary<ulong, SACnetMember> _members = new();
        private readonly object _lock = new();

        public SACnetRegistry(string pluginBaseDirectory, ChatService chatService)
        {
            _filePath = Path.Combine(pluginBaseDirectory, "sacnet_members.json");
            _chatService = chatService;
            Load();
        }

        public void Load()
        {
            lock (_lock)
            {
                if (!File.Exists(_filePath))
                {
                    _members = new Dictionary<ulong, SACnetMember>();
                    Save();
                    return;
                }

                var json = File.ReadAllText(_filePath);
                var list = JsonConvert.DeserializeObject<List<SACnetMember>>(json) ?? new List<SACnetMember>();
                _members = list.ToDictionary(m => m.SteamId, m => m);
            }
        }

        public void Save()
        {
            lock (_lock)
            {
                var list = _members.Values.ToList();
                var json = JsonConvert.SerializeObject(list, Formatting.Indented);
                File.WriteAllText(_filePath, json);
            }
        }

        public bool IsMember(ulong steamId)
        {
            lock (_lock)
            {
                return _members.ContainsKey(steamId) && !_members[steamId].IsBanned;
            }
        }

        public SACnetMember? GetMember(ulong steamId)
        {
            lock (_lock)
            {
                return _members.TryGetValue(steamId, out var member) ? member : null;
            }
        }

        /// <summary>
        /// Пожизненно исключает и банит участника SACnet за использование читов.
        /// </summary>
        public void PermanentlyBan(ulong steamId, string reason)
        {
            lock (_lock)
            {
                if (!_members.TryGetValue(steamId, out var member))
                {
                    return;
                }

                member.IsBanned = true;
                member.BannedAt = DateTime.UtcNow;
                member.BanReason = reason;

                _chatService.PrintSacnetBetrayal(member.Username);
                Save();
            }
        }
    }
}
