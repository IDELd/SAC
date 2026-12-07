using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using SAC.Config;

namespace SAC.Modules
{
    /// <summary>
    /// Детектирует "subtick spam" — аномальные всплески количества одновременных
    /// вводов (нажатий кнопок/событий движения), упакованных в один игровой тик.
    /// Используется читами для обхода серверной валидации через переполнение subtick-очереди.
    /// </summary>
    public class SubtickSpamModule : IModule
    {
        public string Name => "SubtickSpam";

        private readonly SacConfig _config;
        private readonly Action<CCSPlayerController, string, string> _onDetected;
        private readonly Dictionary<ulong, (int tick, int inputCount)> _tickInputs = new();
        private readonly Dictionary<ulong, int> _spamStreak = new();
        private float _multiplier = 1.0f;

        private const int BaseMaxInputsPerTick = 8;
        private const int StreakToTrigger = 3;

        public SubtickSpamModule(SacConfig config, Action<CCSPlayerController, string, string> onDetected)
        {
            _config = config;
            _onDetected = onDetected;
        }

        public void SetSensitivityMultiplier(float multiplier) => _multiplier = multiplier;

        public void OnRoundStart()
        {
            _tickInputs.Clear();
            _spamStreak.Clear();
        }

        public void OnWeaponFire(CCSPlayerController player, EventWeaponFire @event)
        {
        }

        public void OnPlayerHurt(CCSPlayerController victim, CCSPlayerController attacker, EventPlayerHurt @event)
        {
        }

        /// <summary>
        /// Вызывается из SACPlugin при получении подтик-события ввода для игрока
        /// с указанием количества упакованных в текущий тик событий.
        /// </summary>
        public void OnSubtickInputBatch(CCSPlayerController player, int currentTick, int inputCountInTick)
        {
            var steamId = player.SteamID;
            var limit = Math.Max(1, (int)(BaseMaxInputsPerTick * _multiplier));

            if (inputCountInTick <= limit)
            {
                _spamStreak[steamId] = 0;
                return;
            }

            _spamStreak.TryGetValue(steamId, out var streak);
            streak += 1;
            _spamStreak[steamId] = streak;
            _tickInputs[steamId] = (currentTick, inputCountInTick);

            if (streak >= StreakToTrigger)
            {
                _onDetected(player, Name,
                    $"Всплеск подтик-вводов: {inputCountInTick} событий в тике {currentTick}, повторено {streak} раз подряд (порог {limit})");
                _spamStreak[steamId] = 0;
            }
        }
    }
}
