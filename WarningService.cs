using CounterStrikeSharp.API.Core;

namespace SAC.Services
{
    /// <summary>
    /// Показывает игроку предупреждение о сборе анонимных данных SAC при первом подключении к серверу.
    /// </summary>
    public class WarningService
    {
        private readonly HashSet<ulong> _warnedPlayers = new();

        private const string WarningHtml =
            "<font class='fontSize-l' color='orange'>⚠ SAC ⚠</font><br>" +
            "<font class='fontSize-sm' color='#DDDDDD'>" +
            "Этот сервер использует античит SAC.<br>" +
            "Он собирает анонимные логи игры для обучения<br>" +
            "системы SAC 2.0. SteamID хешируется, ник заменяется.<br>" +
            "Продолжая игру, вы соглашаетесь с этим.<br>" +
            "Подробнее: sac.example.com/privacy</font>";

        /// <summary>
        /// Показывает предупреждение игроку, если он ещё не видел его в текущей сессии сервера.
        /// </summary>
        public void ShowWarningIfNeeded(CCSPlayerController player)
        {
            if (_warnedPlayers.Contains(player.SteamID)) return;

            _warnedPlayers.Add(player.SteamID);
            player.PrintToCenterHtml(WarningHtml);
        }

        /// <summary>
        /// Сбрасывает список показанных предупреждений. Вызывается при опустошении сервера.
        /// </summary>
        public void ResetIfServerEmpty(int currentPlayerCount)
        {
            if (currentPlayerCount <= 0)
            {
                _warnedPlayers.Clear();
            }
        }
    }
}
