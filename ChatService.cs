using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;

namespace SAC.Services
{
    /// <summary>
    /// Централизованный сервис для вывода всех текстовых сообщений SAC в чат и HUD.
    /// Тексты сообщений зафиксированы и не должны изменяться без обновления документации.
    /// </summary>
    public class ChatService
    {
        public void PrintCheckStart()
        {
            Server.PrintToChatAll("[СИСТЕМА] [SAC] Проверка на наличие софтеров..!");
        }

        public void PrintDetection(string username, string action)
        {
            Server.PrintToChatAll($"[SAC] Система SAC кикнула игрока под ником {username}. SAC сочла его поведение подозрительным.");
        }

        public void PrintMatchCancelled()
        {
            Server.PrintToChatAll("[SAC] СИСТЕМА SAC ОТМЕНИЛА МАТЧ! Пользователи с читами были заблокированы, а матч отменён!");
        }

        public void PrintMatchCancelledHud()
        {
            var html = "<font color='red' class='fontSize-l'>СИСТЕМА SAC ОТМЕНИЛА МАТЧ!</font><br>" +
                        "<font color='#CCCCCC' class='fontSize-s'>Пользователи с читами были обнаружены и заблокированы.<br>Матч будет перезапущен.</font>";

            foreach (var player in Utilities.GetPlayers())
            {
                if (player is { IsValid: true, IsBot: false })
                {
                    player.PrintToCenterHtml(html);
                }
            }
        }

        public void PrintReportReceived(string targetName)
        {
            Server.PrintToChatAll($"[REPORT] Жалоба на игрока {targetName} была отправлена!");
        }

        public void PrintMatchId(string matchId)
        {
            Server.PrintToChatAll($"[SAC] ID матча: {matchId} | Жалоба: !sac_report или TG-бот: /report {matchId}");
        }

        public void PrintMassCheckStart(string suspectName)
        {
            Server.PrintToChatAll($"[СИСТЕМА] [SAC] Поступило несколько жалоб на {suspectName}. Начинаю тотальную проверку сервера..!");
        }

        public void PrintSacnetBetrayal(string name)
        {
            Server.PrintToChatAll($"[SAC] Игрок {name} исключён из SACnet за использование читов. Пожизненный бан.");
        }

        /// <summary>
        /// Подсказка о том, как подать жалобу. Выводится в начале каждого раунда и матча.
        /// </summary>
        public void PrintTip()
        {
            Server.PrintToChatAll("[SAC] [TIP] Для подачи жалобы на игрока, откройте консоль и введите команду: !sac_report");
        }
    }
}
