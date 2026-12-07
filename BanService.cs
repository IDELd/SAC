using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Cvars;
using CounterStrikeSharp.API.Modules.Menu;
using Newtonsoft.Json;
using SAC.Config;

namespace SAC.Services
{
    /// <summary>
    /// Запись о бане игрока, хранится в bans.json.
    /// </summary>
    public class BanRecord
    {
        [JsonProperty("steamid")]
        public string SteamId { get; set; } = string.Empty;

        [JsonProperty("banned_at")]
        public DateTime BannedAt { get; set; }

        [JsonProperty("expires_at")]
        public DateTime? ExpiresAt { get; set; }

        [JsonProperty("reason")]
        public string Reason { get; set; } = string.Empty;

        [JsonProperty("permanent")]
        public bool Permanent { get; set; }
    }

    /// <summary>
    /// Отвечает за бан обнаруженного читера, отмену соревновательного матча
    /// и предоставление доступа к апелляции.
    /// </summary>
    public class BanService
    {
        private readonly SacConfig _config;
        private readonly ChatService _chatService;
        private readonly DataCollector _dataCollector;
        private readonly SACnetRegistry _sacnetRegistry;
        private readonly string _bansFilePath;
        private readonly object _bansLock = new();
        private Dictionary<ulong, BanRecord> _bans = new();

        private const string EvidenceBaseUrl = "https://your-sac-server.com/evidence";

        public BanService(string pluginBaseDirectory, SacConfig config, ChatService chatService, DataCollector dataCollector, SACnetRegistry sacnetRegistry)
        {
            _config = config;
            _chatService = chatService;
            _dataCollector = dataCollector;
            _sacnetRegistry = sacnetRegistry;
            _bansFilePath = Path.Combine(pluginBaseDirectory, "bans.json");
            LoadBans();
        }

        private void LoadBans()
        {
            lock (_bansLock)
            {
                if (!File.Exists(_bansFilePath))
                {
                    _bans = new Dictionary<ulong, BanRecord>();
                    SaveBans();
                    return;
                }

                var json = File.ReadAllText(_bansFilePath);
                var list = JsonConvert.DeserializeObject<List<BanRecord>>(json) ?? new List<BanRecord>();
                _bans = list
                    .Where(b => ulong.TryParse(b.SteamId, out _))
                    .ToDictionary(b => ulong.Parse(b.SteamId), b => b);
            }
        }

        private void SaveBans()
        {
            lock (_bansLock)
            {
                var json = JsonConvert.SerializeObject(_bans.Values.ToList(), Formatting.Indented);
                File.WriteAllText(_bansFilePath, json);
            }
        }

        /// <summary>
        /// Проверяет, забанен ли игрок в данный момент. Автоматически снимает истёкшие временные баны.
        /// </summary>
        public bool IsBanned(ulong steamId)
        {
            lock (_bansLock)
            {
                if (!_bans.TryGetValue(steamId, out var ban)) return false;

                if (!ban.Permanent && ban.ExpiresAt.HasValue && ban.ExpiresAt.Value <= DateTime.UtcNow)
                {
                    _bans.Remove(steamId);
                    SaveBans();
                    return false;
                }

                return true;
            }
        }

        /// <summary>
        /// Возвращает запись о бане игрока, если он забанен, иначе null.
        /// </summary>
        public BanRecord? GetBan(ulong steamId)
        {
            lock (_bansLock)
            {
                return _bans.TryGetValue(steamId, out var ban) ? ban : null;
            }
        }

        /// <summary>
        /// Банит игрока на указанное количество часов (используется системой прогрессивных предупреждений).
        /// Дополнительно логирует в датасет и отменяет соревновательный матч при необходимости.
        /// </summary>
        public void BanTemporary(ulong steamId, int hours, string reason)
        {
            lock (_bansLock)
            {
                var record = new BanRecord
                {
                    SteamId = steamId.ToString(),
                    BannedAt = DateTime.UtcNow,
                    ExpiresAt = DateTime.UtcNow.AddHours(hours),
                    Reason = reason,
                    Permanent = false
                };

                _bans[steamId] = record;
                SaveBans();
            }

            var player = Utilities.GetPlayers().FirstOrDefault(p => p.IsValid && p.SteamID == steamId);
            var wasSacnetMember = _sacnetRegistry.IsMember(steamId);

            if (wasSacnetMember)
            {
                _sacnetRegistry.PermanentlyBan(steamId, reason);
            }

            if (player != null)
            {
                _dataCollector.MarkAsCheater(player, reason, wasSacnetMember);
                _chatService.PrintDetection(player.PlayerName, reason);
            }

            if (IsCompetitiveMode())
            {
                _chatService.PrintMatchCancelled();
                _chatService.PrintMatchCancelledHud();
                CancelMatch();
            }
        }

        /// <summary>
        /// Основная точка входа при обнаружении чита: банит игрока, логирует в датасет,
        /// исключает из SACnet при необходимости и отменяет соревновательный матч.
        /// </summary>
        public void BanAndCancelMatch(CCSPlayerController cheater, string reason)
        {
            var wasSacnetMember = _sacnetRegistry.IsMember(cheater.SteamID);

            if (wasSacnetMember)
            {
                _sacnetRegistry.PermanentlyBan(cheater.SteamID, reason);
            }

            _dataCollector.MarkAsCheater(cheater, reason, wasSacnetMember);

            _chatService.PrintDetection(cheater.PlayerName, reason);
            Server.PrintToChatAll($"[SAC] Данные игрока {cheater.PlayerName} добавлены в датасет для обучения SAC 2.0.");

            Server.ExecuteCommand($"kickid {cheater.UserId} \"[SAC] Обнаружен чит: {reason}\"");

            if (IsCompetitiveMode())
            {
                _chatService.PrintMatchCancelled();
                _chatService.PrintMatchCancelledHud();
                CancelMatch();
            }
        }

        /// <summary>
        /// Проверяет, является ли текущий режим соревновательным (game_type 0, game_mode 1 или 2).
        /// </summary>
        public bool IsCompetitiveMode()
        {
            var gameTypeCvar = ConVar.Find("game_type");
            var gameModeCvar = ConVar.Find("game_mode");

            if (gameTypeCvar == null || gameModeCvar == null) return false;

            var gameType = gameTypeCvar.GetPrimitiveValue<int>();
            var gameMode = gameModeCvar.GetPrimitiveValue<int>();

            return gameType == 0 && _config.CompetitiveGameModes.Contains(gameMode);
        }

        /// <summary>
        /// Отменяет текущий матч: перезапускает варм-ап и рестартует игру.
        /// </summary>
        public void CancelMatch()
        {
            Server.ExecuteCommand("mp_warmup_start");
            Server.ExecuteCommand("mp_warmup_pausetimer 1");
            Server.ExecuteCommand("mp_restartgame 1");
        }

        /// <summary>
        /// Открывает меню апелляции для забаненного игрока (доступно, например, через отдельный веб-интерфейс).
        /// </summary>
        public void OpenAppealMenu(CCSPlayerController player)
        {
            var menu = new CenterHtmlMenu("Апелляция SAC");

            menu.AddMenuOption("📥 Скачать доказательства", (p, option) =>
            {
                var url = $"{EvidenceBaseUrl}/{p.SteamID}.zip";
                p.PrintToChat($"[SAC] Ссылка на доказательства: {url}");
            });

            menu.AddMenuOption("📝 Подать апелляцию", (p, option) =>
            {
                p.PrintToChat("[SAC] Для подачи апелляции обратитесь в Telegram-бот SAC командой /appeal.");
            });

            MenuManager.OpenCenterHtmlMenu(null, player, menu);
        }
    }
}
