using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using SAC.Modules;

namespace SAC.Services
{
    /// <summary>
    /// Запускает режим массовой проверки сервера: временно ужесточает чувствительность
    /// всех модулей детекции при накоплении достаточного числа жалоб на одного игрока.
    /// </summary>
    public class MassCheckService
    {
        private readonly ChatService _chatService;
        private readonly List<IModule> _modules;

        // Таймеры в CounterStrikeSharp добавляются через метод экземпляра плагина (BasePlugin.AddTimer).
        private readonly BasePlugin _plugin;

        private const float HeightenedSensitivity = 0.5f;
        private const float NormalSensitivity = 1.0f;
        private const float MassCheckDurationSeconds = 180f; // 3 минуты

        public MassCheckService(BasePlugin plugin, ChatService chatService, List<IModule> modules)
        {
            _plugin = plugin;
            _chatService = chatService;
            _modules = modules;
        }

        /// <summary>
        /// Запускает тотальную проверку сервера: усиливает детекцию, объявляет об этом в чате
        /// и планирует автоматический откат чувствительности через 3 минуты.
        /// </summary>
        public void Trigger(ulong suspectSteamId, string suspectName)
        {
            _chatService.PrintMassCheckStart(suspectName);

            foreach (var module in _modules)
            {
                module.SetSensitivityMultiplier(HeightenedSensitivity);
            }

            _plugin.AddTimer(MassCheckDurationSeconds, () =>
            {
                foreach (var module in _modules)
                {
                    module.SetSensitivityMultiplier(NormalSensitivity);
                }
            });
        }
    }
}
