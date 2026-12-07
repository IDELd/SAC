using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using SAC.Config;

namespace SAC.Modules
{
    /// <summary>
    /// Отслеживает признаки внедрённого клиентского кода: подписки на клиентские
    /// события/конвары, недоступные обычному клиенту без модификации процесса игры.
    /// Детекция строится на серверных сигналах, приходящих от античит-хуков клиента.
    /// </summary>
    public class DllInjectionModule : IModule
    {
        public string Name => "DllInjection";

        private readonly SacConfig _config;
        private readonly Action<CCSPlayerController, string, string> _onDetected;
        private readonly HashSet<ulong> _flaggedThisRound = new();
        private float _multiplier = 1.0f;

        public DllInjectionModule(SacConfig config, Action<CCSPlayerController, string, string> onDetected)
        {
            _config = config;
            _onDetected = onDetected;
        }

        public void SetSensitivityMultiplier(float multiplier) => _multiplier = multiplier;

        public void OnRoundStart() => _flaggedThisRound.Clear();

        public void OnWeaponFire(CCSPlayerController player, EventWeaponFire @event)
        {
        }

        public void OnPlayerHurt(CCSPlayerController victim, CCSPlayerController attacker, EventPlayerHurt @event)
        {
        }

        /// <summary>
        /// Вызывается из SACPlugin при получении сигнатуры подозрительного клиентского сигнала
        /// (например, нестандартный ответ на серверный запрос конвара, характерный для внедрённых модулей).
        /// </summary>
        public void ReportSuspiciousClientSignal(CCSPlayerController player, string signalDescription)
        {
            var steamId = player.SteamID;
            if (_flaggedThisRound.Contains(steamId)) return;

            _flaggedThisRound.Add(steamId);
            _onDetected(player, Name,
                $"Обнаружен признак внедрённого клиентского кода: {signalDescription}");
        }
    }
}
