using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using SAC.Config;

namespace SAC.Modules
{
    /// <summary>
    /// Детектирует "de-subticking" — манипуляции с таймингами изменений движения
    /// внутри тика без нормального subtick-интервала, используемые для десинхронизации
    /// серверного и клиентского состояния игрока.
    /// </summary>
    public class DeSubtickingModule : IModule
    {
        public string Name => "DeSubticking";

        private readonly SacConfig _config;
        private readonly Action<CCSPlayerController, string, string> _onDetected;
        private readonly Dictionary<ulong, RollingHistory<double>> _subtickOffsets = new();
        private float _multiplier = 1.0f;

        private const int RequiredSamples = 12;
        private const double MinValidSubtickOffset = 0.0; // тики не должны идти с отрицательным/нулевым интервалом подряд

        public DeSubtickingModule(SacConfig config, Action<CCSPlayerController, string, string> onDetected)
        {
            _config = config;
            _onDetected = onDetected;
        }

        public void SetSensitivityMultiplier(float multiplier) => _multiplier = multiplier;

        public void OnRoundStart() => _subtickOffsets.Clear();

        public void OnWeaponFire(CCSPlayerController player, EventWeaponFire @event)
        {
        }

        public void OnPlayerHurt(CCSPlayerController victim, CCSPlayerController attacker, EventPlayerHurt @event)
        {
        }

        /// <summary>
        /// Вызывается из SACPlugin с offset subtick-события движения, полученным из пользовательской команды.
        /// </summary>
        public void OnSubtickMoveEvent(CCSPlayerController player, double subtickOffset)
        {
            var steamId = player.SteamID;
            if (!_subtickOffsets.TryGetValue(steamId, out var hist))
            {
                hist = new RollingHistory<double>(RequiredSamples);
                _subtickOffsets[steamId] = hist;
            }

            hist.Add(subtickOffset);

            if (hist.Items.Count < RequiredSamples) return;

            var invalidCount = hist.Items.Count(o => o <= MinValidSubtickOffset || o > 1.0);
            var limit = Math.Max(1, (int)(RequiredSamples * 0.5 * _multiplier));

            if (invalidCount >= limit)
            {
                _onDetected(player, Name,
                    $"Некорректные subtick-интервалы движения: {invalidCount} из {RequiredSamples} вне допустимого диапазона");
                hist.Clear();
            }
        }
    }
}
