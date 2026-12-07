using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;

namespace SAC.Modules
{
    /// <summary>
    /// Базовый интерфейс для всех модулей детекции SAC.
    /// Каждый модуль реализует свой алгоритм обнаружения читов
    /// и получает уведомления о ключевых игровых событиях.
    /// </summary>
    public interface IModule
    {
        /// <summary>
        /// Человекочитаемое имя модуля (используется в логах и отчётах).
        /// </summary>
        string Name { get; }

        /// <summary>
        /// Вызывается при нанесении урона одним игроком другому.
        /// </summary>
        void OnPlayerHurt(CCSPlayerController victim, CCSPlayerController attacker, EventPlayerHurt @event);

        /// <summary>
        /// Вызывается при выстреле игрока.
        /// </summary>
        void OnWeaponFire(CCSPlayerController player, EventWeaponFire @event);

        /// <summary>
        /// Вызывается в начале раунда. Используется для сброса накопленной статистики.
        /// </summary>
        void OnRoundStart();

        /// <summary>
        /// Умножает все внутренние пороги модуля на заданный коэффициент.
        /// Используется MassCheckService для временного ужесточения детекции.
        /// </summary>
        void SetSensitivityMultiplier(float multiplier);
    }
}
