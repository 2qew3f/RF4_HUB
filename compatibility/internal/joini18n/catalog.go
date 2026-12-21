package joini18n

var catalog = map[string]translation{
	"检测到 steam_api64.dll，已阻止启动。该文件可能导致游戏无法正常运行，请删除此文件后重试。": {
		En: "Launch blocked: steam_api64.dll may prevent the game from running properly. Delete this file and try again.",
		Fr: "Lancement bloqué : steam_api64.dll peut empêcher le jeu de fonctionner correctement. Supprimez ce fichier et réessayez.",
		Ru: "Запуск заблокирован: steam_api64.dll может мешать работе игры. Удалите этот файл и повторите попытку.",
	},
	"无法检查 steam_api64.dll，已取消启动。请检查游戏目录的访问权限。": {
		En: "Launch canceled: could not check steam_api64.dll. Check access permissions for the game folder.",
		Fr: "Lancement annulé : impossible de vérifier steam_api64.dll. Vérifiez les droits d’accès au dossier du jeu.",
		Ru: "Запуск отменён: не удалось проверить steam_api64.dll. Проверьте права доступа к папке игры.",
	},
	"RF4 开源版启动器": {
		En: "RF4 Open Source Launcher",
		Fr: "Lanceur RF4 open source",
		Ru: "RF4 — лаунчер с открытым исходным кодом",
	},
	"RF4 一键加入": {
		En: "RF4 Quick Join",
		Fr: "Connexion rapide RF4",
		Ru: "Быстрое подключение RF4",
	},
	"RF4 一键还原": {
		En: "RF4 Quick Restore",
		Fr: "Restauration rapide RF4",
		Ru: "Быстрое восстановление RF4",
	},
	"发现 %d 个阻断性问题、%d 个待修复项（详见下方 [失败]）。": {
		En: "Found %d blocking issues and %d items to repair (see [Failed] below).",
		Fr: "%d problèmes bloquants et %d éléments à réparer (voir [Échec] ci-dessous).",
		Ru: "Найдено %d блокирующих проблем и %d элементов для исправления (см. [Ошибка] ниже).",
	},
	"没有阻断性问题，有 %d 个待修复项（多数在 RF4 Hub 中重新启动当前环境后会自动处理）。": {
		En: "No blocking issues. There are %d items to repair; restarting the current environment in RF4 Hub usually fixes most of them.",
		Fr: "Aucun problème bloquant. %d éléments sont à réparer ; redémarrer l’environnement actuel dans RF4 Hub en corrige généralement la plupart.",
		Ru: "Блокирующих проблем нет. Есть %d элементов для исправления; перезапуск текущей среды в RF4 Hub обычно устраняет большинство из них.",
	},
	"各项检查正常。": {
		En: "All checks are normal.",
		Fr: "Toutes les vérifications sont normales.",
		Ru: "Все проверки в норме.",
	},
	"[正常]": {
		En: "[OK]",
		Fr: "[OK]",
		Ru: "[Норма]",
	},
	"[注意]": {
		En: "[Warning]",
		Fr: "[Avertissement]",
		Ru: "[Предупреждение]",
	},
	"[失败]": {
		En: "[Failed]",
		Fr: "[Échec]",
		Ru: "[Ошибка]",
	},
	"[信息]": {
		En: "[Info]",
		Fr: "[Info]",
		Ru: "[Инфо]",
	},
	"RF4 诊断报告": {
		En: "RF4 Diagnostic Report",
		Fr: "Rapport de diagnostic RF4",
		Ru: "Диагностический отчёт RF4",
	},
	"RF4 诊断工具": {
		En: "RF4 Diagnostic Tool",
		Fr: "Outil de diagnostic RF4",
		Ru: "Средство диагностики RF4",
	},
	"生成时间": {
		En: "Generated at",
		Fr: "Généré le",
		Ru: "Время создания",
	},
	"系统": {
		En: "System",
		Fr: "Système",
		Ru: "Система",
	},
	"程序": {
		En: "Program",
		Fr: "Programme",
		Ru: "Программа",
	},
	"结论": {
		En: "Conclusion",
		Fr: "Conclusion",
		Ru: "Результат",
	},
	"阻断性问题 %d 个，待修复项 %d 个": {
		En: "%d blocking issues, %d items to repair",
		Fr: "%d problèmes bloquants, %d éléments à réparer",
		Ru: "%d блокирующих проблем, %d элементов для исправления",
	},
	"报告保存失败": {
		En: "Failed to save the report",
		Fr: "Échec de l’enregistrement du rapport",
		Ru: "Не удалось сохранить отчёт",
	},
	"报告已保存": {
		En: "Report saved",
		Fr: "Rapport enregistré",
		Ru: "Отчёт сохранён",
	},
	"日志文件：": {
		En: "Log file: ",
		Fr: "Fichier journal : ",
		Ru: "Файл журнала: ",
	},
	"如仍有问题，请把本报告和同目录的 %s 一起发回。": {
		En: "If problems remain, send this report together with %s from the same directory.",
		Fr: "Si le problème persiste, envoyez ce rapport avec %s depuis le même dossier.",
		Ru: "Если проблема остаётся, отправьте этот отчёт вместе с %s из той же папки.",
	},
	"按回车键退出…": {
		En: "Press Enter to exit…",
		Fr: "Appuyez sur Entrée pour quitter…",
		Ru: "Нажмите Enter для выхода…",
	},
	"配置文件正常": {
		En: "Configuration file is valid",
		Fr: "Le fichier de configuration est valide",
		Ru: "Файл конфигурации корректен",
	},
	"本机 443 不是服务端占用，正被系统进程 System (PID 4，常见为 IIS/HTTP.sys) 占用；请先停止占用 443 的系统服务或关闭对应程序后重试": {
		En: "Local port 443 is NOT used by the server; it is occupied by System (PID 4, often IIS/HTTP.sys). Stop that system service or process and retry.",
		Fr: "Le port local 443 n’est PAS utilisé par le serveur mais par System (PID 4, souvent IIS/HTTP.sys). Arrêtez ce service système et réessayez.",
		Ru: "Локальный порт 443 занят НЕ сервером, а системным процессом System (PID 4, обычно IIS/HTTP.sys). Остановите соответствующую службу и повторите попытку.",
	},
	"本机 443 被系统进程 System (PID 4，常见为 IIS/HTTP.sys) 占用，无法启动代理；请先停止相关系统服务后重试": {
		En: "Local port 443 is occupied by System (PID 4, often IIS/HTTP.sys), blocking the proxy. Stop that system service and retry.",
		Fr: "Le port local 443 est occupé par System (PID 4, souvent IIS/HTTP.sys), empêchant le proxy de démarrer. Arrêtez ce service et réessayez.",
		Ru: "Локальный порт 443 занят процессом System (PID 4, обычно IIS/HTTP.sys); прокси не может запуститься. Остановите службу и повторите попытку.",
	},
	"本机 443 被其他未知程序占用，登录代理无法启动；请在任务管理器排查并杀掉占用 443 的进程后重试": {
		En: "Local port 443 is occupied by an unknown process, blocking the login proxy. Check Task Manager, kill the process on port 443, and retry.",
		Fr: "Le port local 443 est occupé par un processus inconnu, bloquant le proxy. Terminez le processus sur le port 443 via le Gestionnaire des tâches et réessayez.",
		Ru: "Локальный порт 443 занят неизвестным процессом; прокси входа не может запуститься. Завершите процесс на порту 443 в Диспетчере задач и повторите.",
	},
	"虚拟局域网 (Radmin / 26段)": {
		En: "Virtual LAN (Radmin / 26.x)",
		Fr: "LAN virtuel (Radmin / 26.x)",
		Ru: "Виртуальная ЛВС (Radmin / 26.x)",
	},
	"虚拟局域网 (Hamachi / 25段)": {
		En: "Virtual LAN (Hamachi / 25.x)",
		Fr: "LAN virtuel (Hamachi / 25.x)",
		Ru: "Виртуальная ЛВС (Hamachi / 25.x)",
	},
	"虚拟局域网 (Tailscale / 蒲公英 / EasyTier)": {
		En: "Virtual LAN (Tailscale / CGNAT)",
		Fr: "LAN virtuel (Tailscale / CGNAT)",
		Ru: "Виртуальная ЛВС (Tailscale / CGNAT)",
	},
	"虚拟局域网 (TUN / 虚拟网卡)": {
		En: "Virtual LAN (TUN Adapter)",
		Fr: "LAN virtuel (Adaptateur TUN)",
		Ru: "Виртуальная ЛВС (TUN-адаптер)",
	},
}
