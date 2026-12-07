using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using SAC.Config;

namespace SAC.Modules
{
    /// <summary>
    /// Отслеживает статистику попаданий в голову. Если доля хедшотов среди
    /// достаточно большого числа выстрелов аномально высока — подозрительно.
    /// </summary>
    public class InhumanAccuracyModule : IModule
    {
        public string Name => "InhumanAccuracy";

        private readonly SacConfig _config;
        private readonly Action<CCSPlayerController, string, string> _onDetected;
        private readonly Dictionary<ulong, (int totalHits, int headshots)> _stats = new();
        private float _multiplier = 1.0f;

        private const int MinShotsSample = 50;

        public InhumanAccuracyModule(SacConfig config, Action<CCSPlayerController, string, string> onDetected)
        {
            _config = config;
            _onDetected = onDetected;
        }

        public void SetSensitivityMultiplier(float multiplier) => _multiplier = multiplier;

        public void OnRoundStart()
        {
            // Статистика точности накапливается по всему матчу, поэтому не сбрасывается каждый раунд.
        }

        public void OnWeaponFire(CCSPlayerController player, EventWeaponFire @event)
        {
        }

        public void OnPlayerHurt(CCSPlayerController victim, CCSPlayerController attacker, EventPlayerHurt @event)
        {
            if (attacker == null || attacker.SteamID == victim.SteamID) return;

            var steamId = attacker.SteamID;
            if (!_stats.TryGetValue(steamId, out var stat))
            {
                stat = (0, 0);
            }

            stat.totalHits += 1;
            if (string.Equals(@event.Hitgroup.ToString(), "Head", StringComparison.OrdinalIgnoreCase) || @event.Hitgroup == 1)
            {
                stat.headshots += 1;
            }

            _stats[steamId] = stat;

            if (stat.totalHits < MinShotsSample) return;

            var headshotRatio = (float)stat.headshots / stat.totalHits;
            var threshold = _config.InhumanAccuracyThreshold * _multiplier;

            if (headshotRatio >= threshold)
            {
                _onDetected(attacker, Name,
                    $"Аномальная доля хедшотов: {headshotRatio:P0} из {stat.totalHits} попаданий (порог {threshold:P0})");
                // Сбрасываем счётчик, чтобы не спамить повторными детектами по той же выборке.
                _stats[steamId] = (0, 0);
            }
        }
    }
}
