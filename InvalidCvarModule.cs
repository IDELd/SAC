using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using SAC.Config;

namespace SAC.Modules
{
    /// <summary>
    /// Проверяет защищённые клиентские настройки (cl_*, fov_cs_debug и т.п.) на выход
    /// за пределы допустимого диапазона, что указывает на модификацию клиента.
    /// </summary>
    public class InvalidCvarModule : IModule
    {
        public string Name => "InvalidCvar";

        private readonly SacConfig _config;
        private readonly Action<CCSPlayerController, string, string> _onDetected;
        private float _multiplier = 1.0f;

        // Допустимые диапазоны для защищённых конваров: имя -> (мин, макс).
        private static readonly Dictionary<string, (float min, float max)> AllowedRanges = new()
        {
            { "fov_cs_debug", (0f, 0f) },
            { "cl_crosshair_recoil", (0f, 1f) },
            { "sensitivity", (0.001f, 200f) },
            { "m_yaw", (0.001f, 1f) },
            { "m_pitch", (0.001f, 1f) },
        };

        public InvalidCvarModule(SacConfig config, Action<CCSPlayerController, string, string> onDetected)
        {
            _config = config;
            _onDetected = onDetected;
        }

        public void SetSensitivityMultiplier(float multiplier) => _multiplier = multiplier;

        public void OnRoundStart()
        {
        }

        public void OnWeaponFire(CCSPlayerController player, EventWeaponFire @event)
        {
        }

        public void OnPlayerHurt(CCSPlayerController victim, CCSPlayerController attacker, EventPlayerHurt @event)
        {
        }

        /// <summary>
        /// Вызывается из SACPlugin при получении значения защищённого конвара от клиента
        /// (через QueryCvarValue / OnClientCvarValueReceived).
        /// </summary>
        public void OnCvarValueReceived(CCSPlayerController player, string cvarName, string rawValue)
        {
            if (!AllowedRanges.TryGetValue(cvarName, out var range)) return;
            if (!float.TryParse(rawValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value)) return;

            var min = range.min / _multiplier;
            var max = range.max * _multiplier;

            if (value < min || value > max)
            {
                _onDetected(player, Name,
                    $"Недопустимое значение защищённого конвара {cvarName} = {value} (диапазон {range.min}..{range.max})");
            }
        }
    }
}
