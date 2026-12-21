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
	"登录": {
		En: "Sign in",
		Fr: "Connexion",
		Ru: "Войти",
	},
	"发现 %d 个阻断性问题、%d 个待修复项（详见下方 [失败]）。": {
		En: "Found %d blocking issues and %d items to repair (see [Failed] below).",
		Fr: "%d problèmes bloquants et %d éléments à réparer (voir [Échec] ci-dessous).",
		Ru: "Найдено %d блокирующих проблем и %d элементов для исправления (см. [Ошибка] ниже).",
	},
	"没有阻断性问题，有 %d 个待修复项（多数点一次「启动游戏加入服务器」会自动处理）。": {
		En: "No blocking issues. There are %d items to repair; starting the game usually fixes most of them.",
		Fr: "Aucun problème bloquant. %d éléments sont à réparer ; le lancement du jeu en corrige généralement la plupart.",
		Ru: "Блокирующих проблем нет. Есть %d элементов для исправления; большинство исправляется при запуске игры.",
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
	"登录状态已失效（密码可能已修改或账号已停用），请重新登录": {
		En: "Sign-in session is no longer valid (password changed or account disabled); please sign in again.",
		Fr: "La session n’est plus valide (mot de passe modifié ou compte désactivé) ; veuillez vous reconnecter.",
		Ru: "Сеанс входа недействителен (пароль изменён или аккаунт отключён); войдите снова.",
	},
	"账号或密码错误": {
		En: "Incorrect account or password",
		Fr: "Compte ou mot de passe incorrect",
		Ru: "Неверный аккаунт или пароль",
	},
	"请填写账号和密码": {
		En: "Enter your account and password",
		Fr: "Saisissez votre compte et votre mot de passe",
		Ru: "Введите аккаунт и пароль",
	},
	"请填写服务器 IP/地址": {
		En: "Enter the server IP or address",
		Fr: "Saisissez l’IP ou l’adresse du serveur",
		Ru: "Введите IP или адрес сервера",
	},
	"服务器地址为空": {
		En: "Server address is empty",
		Fr: "L’adresse du serveur est vide",
		Ru: "Адрес сервера пуст",
	},
	"请填写游戏根目录": {
		En: "Enter the game root directory",
		Fr: "Saisissez le dossier racine du jeu",
		Ru: "Укажите корневую папку игры",
	},
	"登录尝试过于频繁，请稍后重试": {
		En: "Too many sign-in attempts; please try again later",
		Fr: "Trop de tentatives de connexion ; réessayez plus tard",
		Ru: "Слишком много попыток входа; повторите позже",
	},
	"登录请求被网关拒绝": {
		En: "Sign-in request was rejected by the gateway",
		Fr: "La demande de connexion a été refusée par la passerelle",
		Ru: "Запрос входа отклонён шлюзом",
	},
	"网关登录或证书服务暂不可用": {
		En: "Gateway login or certificate service is temporarily unavailable",
		Fr: "Le service de connexion ou de certificat de la passerelle est temporairement indisponible",
		Ru: "Служба входа или сертификатов шлюза временно недоступна",
	},
	"登录响应证书与 TLS 对端证书不一致": {
		En: "Login response certificate does not match the TLS peer certificate",
		Fr: "Le certificat de la réponse de connexion ne correspond pas au certificat TLS",
		Ru: "Сертификат ответа входа не совпадает с сертификатом TLS",
	},
	"登录响应缺少有效令牌或到期时间": {
		En: "Login response is missing a valid token or expiration time",
		Fr: "La réponse de connexion ne contient pas de jeton valide ou de date d’expiration",
		Ru: "В ответе входа отсутствует действительный токен или срок действия",
	},
	"登录响应超出大小限制": {
		En: "Login response exceeded size limit",
		Fr: "La réponse de connexion dépasse la taille maximale",
		Ru: "Ответ входа превысил допустимый размер",
	},
	"登录缓存不完整": {
		En: "Cached login session is incomplete",
		Fr: "Le cache de connexion est incomplet",
		Ru: "Кэш сеанса входа неполон",
	},
	"登录缓存属于其他服务器": {
		En: "Cached login belongs to a different server",
		Fr: "La session en cache appartient à un autre serveur",
		Ru: "Кэш входа относится к другому серверу",
	},
	"登录缓存属于其他账号": {
		En: "Cached login belongs to a different account",
		Fr: "La session en cache appartient à un autre compte",
		Ru: "Кэш входа относится к другому аккаунту",
	},
	"登录令牌已过期，请重新登录": {
		En: "Login token expired; please sign in again",
		Fr: "Le jeton de connexion a expiré ; veuillez vous reconnecter",
		Ru: "Срок действия токена истёк; войдите снова",
	},
	"服务器证书已变化，请重新登录": {
		En: "Server certificate changed; please sign in again",
		Fr: "Le certificat du serveur a changé ; veuillez vous reconnecter",
		Ru: "Сертификат сервера изменился; войдите снова",
	},
	"hosts 已恢复官方解析": {
		En: "Hosts restored to official resolution",
		Fr: "Hosts rétabli vers les serveurs officiels",
		Ru: "Hosts восстановлен к официальным адресам",
	},
	"hosts 已是官方解析": {
		En: "Hosts already uses official resolution",
		Fr: "Hosts utilise déjà la résolution officielle",
		Ru: "Hosts уже настроен на официальные адреса",
	},
	"已移除本服证书": {
		En: "Removed local server certificates",
		Fr: "Certificats du serveur local supprimés",
		Ru: "Сертификаты локального сервера удалены",
	},
	"证书存储中没有本服证书": {
		En: "No local server certificate found in store",
		Fr: "Aucun certificat du serveur local dans le magasin",
		Ru: "Сертификаты локального сервера в хранилище не найдены",
	},
	"没有福袋补丁安装记录": {
		En: "No lucky-bag pond patch installation record found",
		Fr: "Aucune trace d’installation du patch bassin",
		Ru: "Записей об установке патча не найдено",
	},
	"客户端文件保持原始版本；.rf4-local / .rf4-mod 内的备份已保留。": {
		En: "Client files remain unmodified; backups inside .rf4-local / .rf4-mod were preserved.",
		Fr: "Les fichiers du client restent intacts ; les sauvegardes dans .rf4-local / .rf4-mod sont conservées.",
		Ru: "Файлы клиента не изменены; резервные копии в .rf4-local / .rf4-mod сохранены.",
	},
	"hosts 文件无法读取": {
		En: "Unable to read Hosts file",
		Fr: "Impossible de lire le fichier Hosts",
		Ru: "Не удалось прочитать файл Hosts",
	},
	"未知程序": {
		En: "Unknown process",
		Fr: "Processus inconnu",
		Ru: "Неизвестный процесс",
	},
}
