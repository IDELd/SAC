using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using Newtonsoft.Json;
using SAC.Config;

namespace SAC.Services
{
    /// <summary>
    /// Запись счётчика предупреждений одного игрока, хранится в warnings.json.
    /// </summary>
    public class WarningRecord
    {
        [JsonProperty("steamid")]
        public ulong SteamId { get; set; }

        [JsonProperty("attempts")]
        public int Attempts { get; set; }

        [JsonProperty("rounds_since_last_detection")]
        public int RoundsSinceLastDetection { get; set; }
    }

    /// <summary>
    /// Реализует систему из 4 прогрессивных предупреждений читеру перед окончательным баном:
    /// попытки 1-2 — простое убийство (slay), попытка 3 — обнуление баланса + slay,
    /// попытка 4 — бан на 168 часов и кик. Счётчик сохраняется между сессиями в warnings.json
    /// и сбрасывается после N "чистых" раундов без единого срабатывания детекторов.
    /// </summary>
    public class WarningCounterService
    {
        private readonly SacConfig _config;
        private readonly BanService _banService;
        private readonly DataCollector _dataCollector;
        private readonly string _filePath;
        private readonly object _lock = new();

        private Dictionary<ulong, WarningRecord> _records = new();

        public WarningCounterService(string pluginBaseDirectory, SacConfig config, BanService banService, DataCollector dataCollector)
        {
            _config = config;
            _banService = banService;
            _dataCollector = dataCollector;
            _filePath = Path.Combine(pluginBaseDirectory, "warnings.json");
            Load();
        }

        public void Load()
        {
            lock (_lock)
            {
                if (!File.Exists(_filePath))
                {
                    _records = new Dictionary<ulong, WarningRecord>();
                    Save();
                    return;
                }

                var json = File.ReadAllText(_filePath);
                var list = JsonConvert.DeserializeObject<List<WarningRecord>>(json) ?? new List<WarningRecord>();
                _records = list.ToDictionary(r => r.SteamId, r => r);
            }
        }

        public void Save()
        {
            lock (_lock)
            {
                var json = JsonConvert.SerializeObject(_records.Values.ToList(), Formatting.Indented);
                File.WriteAllText(_filePath, json);
            }
        }

        /// <summary>
        /// Регистрирует срабатывание детектора у игрока и применяет соответствующую попытке реакцию.
        /// Возвращает номер применённой попытки (1-4).
        /// </summary>
        public int RegisterDetection(CCSPlayerController player, string moduleName, string reason)
        {
            lock (_lock)
            {
                var steamId = player.SteamID;
                if (!_records.TryGetValue(steamId, out var record))
                {
                    record = new WarningRecord { SteamId = steamId, Attempts = 0, RoundsSinceLastDetection = 0 };
                    _records[steamId] = record;
                }

                record.Attempts = Math.Min(record.Attempts + 1, _config.WarningAttemptsBeforeBan);
                record.RoundsSinceLastDetection = 0;

                ApplyAttempt(player, record.Attempts, moduleName, reason);
                LogAttempt(player, record.Attempts, moduleName, reason);

                Save();
                return record.Attempts;
            }
        }

        private void ApplyAttempt(CCSPlayerController player, int attempt, string moduleName, string reason)
        {
            var max = _config.WarningAttemptsBeforeBan;

            switch (attempt)
            {
                case 1:
                    ShowWarningHtml(player, 1, max);
                    SlayPlayer(player);
                    break;

                case 2:
                    ShowWarningHtml(player, 2, max);
                    SlayPlayer(player);
                    break;

                case 3:
                    ShowWarningHtml(player, 3, max);
                    ZeroOutBalance(player);
                    SlayPlayer(player);
                    break;

                default: // 4-я и последующие попытки — окончательный бан
                    ShowFinalWarningHtml(player, max);
                    SlayPlayer(player);
                    _banService.BanTemporary(player.SteamID, _config.BanDurationHours,
                        $"Cheat detected after {max} warnings ({moduleName}: {reason})");
                    Server.ExecuteCommand($"kickid {player.UserId} \"[SAC] Вы забанены на {_config.BanDurationHours} часов\"");
                    break;
            }
        }

        private void ShowWarningHtml(CCSPlayerController player, int attempt, int max)
        {
            var html = "<font color='red' size='24'>У вас обнаружен чит!</font><br/>" +
                        "<font color='white' size='18'>Пожалуйста выключите его!</font><br/>" +
                        $"<font color='yellow' size='16'>Попытка {attempt}/{max}</font>";
            player.PrintToCenterHtml(html);
        }

        private void ShowFinalWarningHtml(CCSPlayerController player, int max)
        {
            var html = "<font color='red' size='24'>У вас обнаружен чит!</font><br/>" +
                        $"<font color='white' size='18'>Вы будете забанены на {_config.BanDurationHours} часов!</font><br/>" +
                        $"<font color='yellow' size='16'>Попытка {max}/{max}</font>";
            player.PrintToCenterHtml(html);
        }

        private void SlayPlayer(CCSPlayerController player)
        {
            var pawn = player.PlayerPawn?.Value;
            if (pawn != null && pawn.IsValid)
            {
                pawn.CommitSuicide(false, true);
            }
            else
            {
                Server.ExecuteCommand($"slay {player.UserId}");
            }
        }

        private void ZeroOutBalance(CCSPlayerController player)
        {
            var moneyServices = player.InGameMoneyServices;
            if (moneyServices == null) return;

            // У CCSPlayerController_InGameMoneyServices нет поля TotalMoneyEarned в актуальном API —
            // обнуляем только текущий баланс (Account).
            moneyServices.Account = 0;
            Utilities.SetStateChanged(player, "CCSPlayerController", "m_pInGameMoneyServices");
        }

        private void LogAttempt(CCSPlayerController player, int attempt, string moduleName, string reason)
        {
            var record = new
            {
                attempt,
                module = moduleName,
                reason
            };

            _dataCollector.LogWarning(player, record);
        }

        /// <summary>
        /// Вызывается в начале каждого раунда: увеличивает счётчик "чистых" раундов у всех
        /// игроков с накопленными попытками и сбрасывает их при достижении порога.
        /// </summary>
        public void OnRoundStart()
        {
            lock (_lock)
            {
                var changed = false;

                foreach (var record in _records.Values.Where(r => r.Attempts > 0))
                {
                    record.RoundsSinceLastDetection += 1;
                    if (record.RoundsSinceLastDetection >= _config.WarningResetAfterCleanRounds)
                    {
                        record.Attempts = 0;
                        record.RoundsSinceLastDetection = 0;
                    }
                    changed = true;
                }

                if (changed)
                {
                    Save();
                }
            }
        }
    }
}
