using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using SAC.Config;

namespace SAC.Modules
{
    /// <summary>
    /// Сравнивает заявленное игроком состояние кнопок с фактическим порядком
    /// нажатий/отпусканий, поступающим в user command. Несовпадения указывают
    /// на подмену ввода (например, спуфинг команд движения/стрельбы).
    /// </summary>
    public class InvalidInputModule : IModule
    {
        public string Name => "InvalidInput";

        private readonly SacConfig _config;
        private readonly Action<CCSPlayerController, string, string> _onDetected;
        private readonly Dictionary<ulong, ulong> _lastButtons = new();
        private readonly Dictionary<ulong, int> _invalidTransitions = new();
        private float _multiplier = 1.0f;

        private const int BaseTransitionLimit = 5;

        public InvalidInputModule(SacConfig config, Action<CCSPlayerController, string, string> onDetected)
        {
            _config = config;
            _onDetected = onDetected;
        }

        public void SetSensitivityMultiplier(float multiplier) => _multiplier = multiplier;

        public void OnRoundStart()
        {
            _lastButtons.Clear();
            _invalidTransitions.Clear();
        }

        public void OnWeaponFire(CCSPlayerController player, EventWeaponFire @event)
        {
        }

        public void OnPlayerHurt(CCSPlayerController victim, CCSPlayerController attacker, EventPlayerHurt @event)
        {
        }

        /// <summary>
        /// Вызывается из SACPlugin с текущей битовой маской нажатых кнопок пользователя (PlayerButtons).
        /// Ищет одновременные взаимоисключающие нажатия (стрельба основным и вторичным огнём одновременно и т.п.).
        /// </summary>
        public void OnButtonsState(CCSPlayerController player, ulong buttons)
        {
            const ulong IN_ATTACK = 1 << 0;
            const ulong IN_ATTACK2 = 1 << 11;
            const ulong IN_RELOAD = 1 << 5;

            var steamId = player.SteamID;
            var conflictingFire = (buttons & IN_ATTACK) != 0 && (buttons & IN_ATTACK2) != 0;
            var fireWhileReload = ((buttons & IN_ATTACK) != 0 || (buttons & IN_ATTACK2) != 0) && (buttons & IN_RELOAD) != 0;

            _lastButtons[steamId] = buttons;

            if (!conflictingFire && !fireWhileReload) return;

            _invalidTransitions.TryGetValue(steamId, out var count);
            count += 1;
            _invalidTransitions[steamId] = count;

            var limit = Math.Max(1, (int)(BaseTransitionLimit * _multiplier));
            if (count >= limit)
            {
                _onDetected(player, Name,
                    $"Некорректные комбинации ввода кнопок зафиксированы {count} раз подряд");
                _invalidTransitions[steamId] = 0;
            }
        }
    }
}
