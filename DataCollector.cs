using System.Security.Cryptography;
using System.Text;
using CounterStrikeSharp.API.Core;
using Newtonsoft.Json;

namespace SAC.Services
{
    /// <summary>
    /// Собирает анонимизированный датасет игровых событий для будущего обучения SAC 2.0.
    /// Все идентификаторы игроков хешируются, ники заменяются на обезличенные.
    /// </summary>
    public class DataCollector
    {
        private readonly string _baseDir;
        private readonly string _salt;

        private const string RawDir = "raw";
        private const string CleanDir = "clean";
        private const string CheatDir = "cheat";
        private const string MetaDir = "meta";
        private const string WarningsDir = "warnings";
        private const string PlayersDir = "players";
        private const string DemosDir = "demos";

        private readonly Dictionary<ulong, string> _anonNameCache = new();
        private readonly object _writeLock = new();

        public DataCollector(string pluginBaseDirectory, string salt)
        {
            _baseDir = Path.Combine(pluginBaseDirectory, "dataset");
            _salt = salt;

            Directory.CreateDirectory(Path.Combine(_baseDir, RawDir));
            Directory.CreateDirectory(Path.Combine(_baseDir, CleanDir));
            Directory.CreateDirectory(Path.Combine(_baseDir, CheatDir));
            Directory.CreateDirectory(Path.Combine(_baseDir, MetaDir));
            Directory.CreateDirectory(Path.Combine(_baseDir, WarningsDir));
            Directory.CreateDirectory(Path.Combine(_baseDir, PlayersDir));
            Directory.CreateDirectory(Path.Combine(_baseDir, DemosDir));
        }

        /// <summary>
        /// Возвращает абсолютный путь к папке для демок (используется SACPlugin для tv_record).
        /// </summary>
        public string GetDemosDirectory() => Path.Combine(_baseDir, DemosDir);

        /// <summary>
        /// Хеширует SteamID игрока солью SHA-256, возвращает первые 12 hex-символов.
        /// </summary>
        public string HashSteamId(ulong steamId)
        {
            using var sha256 = SHA256.Create();
            var bytes = Encoding.UTF8.GetBytes($"{steamId}:{_salt}");
            var hash = sha256.ComputeHash(bytes);
            var hex = Convert.ToHexString(hash).ToLowerInvariant();
            return hex[..12];
        }

        /// <summary>
        /// Возвращает обезличенный ник вида player_XXXX, стабильный для одного SteamID в рамках сессии сервера.
        /// </summary>
        public string AnonymizeName(ulong steamId)
        {
            if (_anonNameCache.TryGetValue(steamId, out var cached)) return cached;

            var hash = HashSteamId(steamId);
            var shortId = hash[..4];
            var anon = $"player_{shortId}";
            _anonNameCache[steamId] = anon;
            return anon;
        }

        /// <summary>
        /// Записывает событие в raw/, а также в clean/, если игрок состоит в SACnet.
        /// </summary>
        public void LogEvent(CCSPlayerController player, string type, object data, bool isSacnetMember)
        {
            var record = new
            {
                timestamp = DateTime.UtcNow.ToString("O"),
                steamid_hash = HashSteamId(player.SteamID),
                anon_name = AnonymizeName(player.SteamID),
                type,
                data
            };

            var line = JsonConvert.SerializeObject(record);

            AppendLine(RawDir, line);
            if (isSacnetMember)
            {
                AppendLine(CleanDir, line);
            }

            AppendPlayerLine(player, line);
        }

        /// <summary>
        /// Записывает событие срабатывания системы прогрессивных предупреждений в dataset/warnings/.
        /// </summary>
        public void LogWarning(CCSPlayerController player, object data)
        {
            var record = new
            {
                timestamp = DateTime.UtcNow.ToString("O"),
                steamid_hash = HashSteamId(player.SteamID),
                anon_name = AnonymizeName(player.SteamID),
                type = "warning",
                data
            };

            var line = JsonConvert.SerializeObject(record);
            AppendLine(WarningsDir, line);
            AppendPlayerLine(player, line);
        }

        /// <summary>
        /// Дописывает событие в персональный журнал игрока: dataset/players/<anon_id>/<дата>_session.jsonl,
        /// а также обновляет meta.json с его текущим статусом.
        /// </summary>
        private void AppendPlayerLine(CCSPlayerController player, string line)
        {
            var anonId = HashSteamId(player.SteamID);
            var playerDir = Path.Combine(_baseDir, PlayersDir, anonId);

            lock (_writeLock)
            {
                Directory.CreateDirectory(playerDir);

                var sessionFile = Path.Combine(playerDir, $"{DateTime.UtcNow:yyyy-MM-dd}_session.jsonl");
                File.AppendAllText(sessionFile, line + Environment.NewLine);

                var metaFile = Path.Combine(playerDir, "meta.json");
                var meta = new
                {
                    steamid_hash = anonId,
                    anon_name = AnonymizeName(player.SteamID),
                    last_seen = DateTime.UtcNow.ToString("O")
                };
                File.WriteAllText(metaFile, JsonConvert.SerializeObject(meta, Formatting.Indented));
            }
        }

        /// <summary>
        /// Помечает игрока как читера в датасете (отдельный набор для обучения детектора).
        /// </summary>
        public void MarkAsCheater(CCSPlayerController player, string reason, bool wasSacnetMember)
        {
            var record = new
            {
                timestamp = DateTime.UtcNow.ToString("O"),
                steamid_hash = HashSteamId(player.SteamID),
                anon_name = AnonymizeName(player.SteamID),
                type = "cheater_marker",
                reason,
                betrayal = wasSacnetMember
            };

            var line = JsonConvert.SerializeObject(record);
            AppendLine(CheatDir, line);
        }

        /// <summary>
        /// Сохраняет метаданные матча (карта, участники, файл демки) в meta/match_<id>.json.
        /// </summary>
        public void SaveMatchMeta(string matchId, string mapName, IEnumerable<CCSPlayerController> players, string? demoFile = null)
        {
            var meta = new
            {
                match_id = matchId,
                map = mapName,
                started_at = DateTime.UtcNow.ToString("O"),
                demo_file = demoFile,
                players = players.Select(p => new
                {
                    steamid_hash = HashSteamId(p.SteamID),
                    anon_name = AnonymizeName(p.SteamID)
                })
            };

            var path = Path.Combine(_baseDir, MetaDir, $"match_{matchId}.json");
            var json = JsonConvert.SerializeObject(meta, Formatting.Indented);

            lock (_writeLock)
            {
                File.WriteAllText(path, json);
            }
        }

        /// <summary>
        /// Дописывает путь к файлу демки в уже сохранённые метаданные матча (вызывается при tv_record).
        /// </summary>
        public void AttachDemoFile(string matchId, string demoFile)
        {
            var path = Path.Combine(_baseDir, MetaDir, $"match_{matchId}.json");

            lock (_writeLock)
            {
                if (!File.Exists(path)) return;

                var json = File.ReadAllText(path);
                var meta = JsonConvert.DeserializeObject<Dictionary<string, object>>(json) ?? new Dictionary<string, object>();
                meta["demo_file"] = demoFile;
                File.WriteAllText(path, JsonConvert.SerializeObject(meta, Formatting.Indented));
            }
        }

        private void AppendLine(string subDir, string line)
        {
            var fileName = $"{DateTime.UtcNow:yyyy-MM-dd}.jsonl";
            var path = Path.Combine(_baseDir, subDir, fileName);

            lock (_writeLock)
            {
                File.AppendAllText(path, line + Environment.NewLine);
            }
        }
    }
}
