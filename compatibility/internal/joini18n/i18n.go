package joini18n

import (
	"fmt"
	"regexp"
	"strings"
)

// Default is the source language used by the join diagnostics and CLI messages.
const Default = "zh"

func IsSupported(code string) bool {
	switch code {
	case "zh", "en", "fr", "ru", "pt":
		return true
	}
	return false
}

// Normalize accepts common locale tags as well as the UI language codes.
func Normalize(tag string) string {
	tag = strings.ToLower(strings.TrimSpace(tag))
	if i := strings.IndexAny(tag, "_,;"); i >= 0 {
		tag = tag[:i]
	}
	if i := strings.IndexByte(tag, '-'); i >= 0 {
		tag = tag[:i]
	}
	switch tag {
	case "zh", "chs", "cn":
		return "zh"
	case "en":
		return "en"
	case "fr":
		return "fr"
	case "ru":
		return "ru"
	case "pt":
		return "pt"
	default:
		return ""
	}
}

// Resolve applies the join launcher preference order: CLI > env > saved > OS > zh.
func Resolve(cli, env, saved, system string) string {
	for _, value := range []string{cli, env, saved, system} {
		if code := Normalize(value); code != "" {
			return code
		}
	}
	return Default
}

func primaryLanguageSubtag(tag string) string {
	tag = strings.ToLower(strings.TrimSpace(tag))
	if i := strings.IndexAny(tag, "_,;-."); i >= 0 {
		tag = tag[:i]
	}
	return tag
}

// ReconcileStartupLanguage 处理系统语言变化。旧配置没有系统语言基准时，
// 保留玩家手动选择的语言，只初始化系统基准；系统基准确实变化时清空手动语言。
// changed 为 true 表示返回值与输入不同，调用方需要持久化配置。
func ReconcileStartupLanguage(savedLanguage, savedSystem, currentSystem string) (language, system string, changed bool) {
	current := primaryLanguageSubtag(currentSystem)
	if current == "" {
		return savedLanguage, savedSystem, false
	}
	previous := primaryLanguageSubtag(savedSystem)
	switch {
	case previous == "":
		return savedLanguage, current, true
	case previous != current:
		return "", current, true
	default:
		return savedLanguage, savedSystem, false
	}
}

type translation struct {
	En string
	Fr string
	Ru string
	Pt string
}

// Text translates a complete user-facing string. The Chinese source is the key
// so existing join error paths can be localized at their display boundary
// without duplicating a second technical error model.
func Text(lang, source string) string {
	lang = Normalize(lang)
	if lang == "" {
		lang = Default
	}
	if lang == Default {
		return source
	}
	if item, ok := catalog[source]; ok {
		return item.forLanguage(lang, source)
	}
	for _, rule := range textRules {
		match := rule.pattern.FindStringSubmatch(source)
		if match == nil {
			continue
		}
		if rule.post != nil {
			return rule.post(lang, match)
		}
		return fillTemplate(rule.text.forLanguage(lang, source), match)
	}
	return source
}

func translateJoinedList(lang, raw, splitSep, joinSep string) string {
	parts := strings.Split(raw, splitSep)
	out := make([]string, 0, len(parts))
	for _, p := range parts {
		p = strings.TrimSpace(p)
		if p != "" {
			out = append(out, Text(lang, p))
		}
	}
	return strings.Join(out, joinSep)
}

// Sprintf localizes a format string before formatting runtime values.
func Sprintf(lang, format string, args ...any) string {
	return fmt.Sprintf(Text(lang, format), args...)
}

func (t translation) forLanguage(lang, fallback string) string {
	var value string
	switch lang {
	case "en":
		value = t.En
	case "fr":
		value = t.Fr
	case "ru":
		value = t.Ru
	case "pt":
		value = t.Pt
	}
	if value == "" && lang != "en" {
		value = t.En
	}
	if value == "" {
		return fallback
	}
	return value
}

type textRule struct {
	pattern *regexp.Regexp
	text    translation
	post    func(lang string, match []string) string
}

func fillTemplate(template string, match []string) string {
	for i := len(match) - 1; i >= 1; i-- {
		template = strings.ReplaceAll(template, fmt.Sprintf("${%d}", i), match[i])
	}
	return template
}

var textRules []textRule

func init() {
	textRules = []textRule{

		{
			pattern: regexp.MustCompile(`^保存配置失败: (.*)$`),
			text: translation{
				En: "Failed to save configuration: ${1}",
				Fr: "Échec de l’enregistrement de la configuration : ${1}",
				Ru: "Не удалось сохранить конфигурацию: ${1}",
				Pt: "Falha ao salvar a configuração: ${1}",
			},
		},

		{
			pattern: regexp.MustCompile(`^游戏目录不存在或无法访问（网络盘/离线盘会超时）: (.*)$`),
			text: translation{
				En: "Game directory does not exist or is inaccessible (network/offline drives may time out): ${1}",
				Fr: "Le dossier du jeu est introuvable ou inaccessible (les lecteurs réseau/hors ligne peuvent expirer) : ${1}",
				Ru: "Папка игры не существует или недоступна (сетевые/автономные диски могут не отвечать): ${1}",
				Pt: "A pasta do jogo não existe ou está inacessível (unidades de rede/offline podem expirar): ${1}",
			},
		},
		{
			pattern: regexp.MustCompile(`^目录下没有 rf4_x64\.exe: (.*)$`),
			text: translation{
				En: "rf4_x64.exe was not found in the directory: ${1}",
				Fr: "rf4_x64.exe est absent du dossier : ${1}",
				Ru: "В папке нет rf4_x64.exe: ${1}",
				Pt: "rf4_x64.exe não foi encontrado na pasta: ${1}",
			},
		},

		{
			pattern: regexp.MustCompile(`^程序发生异常：(.*)$`),
			text: translation{
				En: "The program encountered an error: ${1}",
				Fr: "Le programme a rencontré une erreur : ${1}",
				Ru: "В программе произошла ошибка: ${1}",
				Pt: "O programa encontrou um erro: ${1}",
			},
		},

		{
			pattern: regexp.MustCompile(`^无法连接本地服务端 (.*)（请确认.*）$`),
			text: translation{
				En: "Cannot connect to the local server at ${1}. Make sure the local server is running.",
				Fr: "Impossible de joindre le serveur local à ${1}. Vérifiez que le serveur local est démarré.",
				Ru: "Не удалось подключиться к локальному серверу ${1}. Убедитесь, что локальный сервер запущен.",
				Pt: "Não foi possível conectar ao servidor local em ${1}. Confirme que o servidor local está em execução.",
			},
		},
		{
			pattern: regexp.MustCompile(`^无法连接局域网服务端 (.*)（请确认.*）$`),
			text: translation{
				En: "Cannot connect to the LAN server at ${1}. Make sure the host server is running and firewall allows the port.",
				Fr: "Impossible de joindre le serveur LAN à ${1}. Vérifiez que le serveur hôte fonctionne et que le pare-feu autorise le port.",
				Ru: "Не удалось подключиться к серверу LAN ${1}. Убедитесь, что сервер запущен и порт открыт в брандмауэре.",
				Pt: "Não foi possível conectar ao servidor LAN em ${1}. Confirme que o servidor do anfitrião está ligado e que o firewall libera a porta.",
			},
		},

		{
			pattern: regexp.MustCompile(`^本机 443 已由服务端 (.*) \(PID ([0-9]+)\) 正常监听$`),
			text: translation{
				En: "Local port 443 is actively listened by server ${1} (PID ${2})",
				Fr: "Le port local 443 est bien écouté par le serveur ${1} (PID ${2})",
				Ru: "Локальный порт 443 прослушивается сервером ${1} (PID ${2})",
				Pt: "A porta local 443 está sendo usada pelo servidor ${1} (PID ${2})",
			},
		},
		{
			pattern: regexp.MustCompile(`^本机 443 不是服务端占用，正被 (.*) \(PID ([0-9]+)\) 占用；请先在任务管理器或执行 taskkill /F /PID ([0-9]+) 杀掉该进程后重试$`),
			text: translation{
				En: "Local port 443 is NOT used by the server; it is occupied by ${1} (PID ${2}). Kill it in Task Manager or run taskkill /F /PID ${3} and retry.",
				Fr: "Le port local 443 n’est PAS utilisé par le serveur mais par ${1} (PID ${2}). Terminez-le via le Gestionnaire des tâches ou taskkill /F /PID ${3} et réessayez.",
				Ru: "Локальный порт 443 занят НЕ сервером, а процессом ${1} (PID ${2}). Завершите его в Диспетчере задач или через taskkill /F /PID ${3} и повторите.",
				Pt: "A porta local 443 não está com o servidor; ela está ocupada por ${1} (PID ${2}). Encerre no Gerenciador de Tarefas ou rode taskkill /F /PID ${3} e tente de novo.",
			},
		},
		{
			pattern: regexp.MustCompile(`^本机 443 被 (.*) \(PID ([0-9]+)\) 占用，登录代理无法启动；请先在任务管理器或执行 taskkill /F /PID ([0-9]+) 杀掉该进程后重试$`),
			text: translation{
				En: "Local port 443 is occupied by ${1} (PID ${2}), blocking the login proxy. Kill it in Task Manager or run taskkill /F /PID ${3} and retry.",
				Fr: "Le port local 443 est occupé par ${1} (PID ${2}), bloquant le proxy. Terminez-le via le Gestionnaire des tâches ou taskkill /F /PID ${3} et réessayez.",
				Ru: "Локальный порт 443 занят процессом ${1} (PID ${2}); прокси входа не может запуститься. Завершите его или выполните taskkill /F /PID ${3} и повторите.",
				Pt: "A porta local 443 está ocupada por ${1} (PID ${2}) e bloqueia o proxy de login. Encerre no Gerenciador de Tarefas ou rode taskkill /F /PID ${3} e tente de novo.",
			},
		},
		{
			pattern: regexp.MustCompile(`^本机 443 被本地服务端 (.*) \(PID ([0-9]+)\) 占用，无法启动 443 代理；请先停止本地服务端或执行 taskkill /F /PID ([0-9]+) 后重试$`),
			text: translation{
				En: "Local port 443 is occupied by local server ${1} (PID ${2}), blocking the proxy. Stop the local server or run taskkill /F /PID ${3} and retry.",
				Fr: "Le port local 443 est occupé par le serveur local ${1} (PID ${2}), bloquant le proxy. Arrêtez-le ou exécutez taskkill /F /PID ${3} et réessayez.",
				Ru: "Локальный порт 443 занят локальным сервером ${1} (PID ${2}); прокси не может запуститься. Остановите сервер или выполните taskkill /F /PID ${3} и повторите.",
				Pt: "A porta local 443 está ocupada pelo servidor local ${1} (PID ${2}) e bloqueia o proxy. Pare o servidor local ou rode taskkill /F /PID ${3} e tente de novo.",
			},
		},
		{
			pattern: regexp.MustCompile(`^(.*) 当前被 (.*) \(PID ([0-9]+)\) 占用，并非服务端 gateway\.exe；请先杀掉该进程（taskkill /F /PID ([0-9]+)）后再启动服务端重试$`),
			text: translation{
				En: "${1} is occupied by ${2} (PID ${3}) instead of gateway.exe. Kill it (taskkill /F /PID ${4}), then start the server and retry.",
				Fr: "${1} est occupé par ${2} (PID ${3}) au lieu de gateway.exe. Terminez ce processus (taskkill /F /PID ${4}) puis relancez le serveur.",
				Ru: "Адрес ${1} занят процессом ${2} (PID ${3}), а не gateway.exe. Завершите процесс (taskkill /F /PID ${4}) и запустите сервер снова.",
				Pt: "${1} está ocupada por ${2} (PID ${3}) em vez de gateway.exe. Encerre (taskkill /F /PID ${4}), inicie o servidor e tente de novo.",
			},
		},
		{
			pattern: regexp.MustCompile(`^(.*) 当前被系统进程 System \(PID 4，常见为 IIS/HTTP\.sys\) 占用，并非服务端 gateway\.exe；请先停止相关系统服务后再启动服务端重试$`),
			text: translation{
				En: "${1} is occupied by System (PID 4, often IIS/HTTP.sys) instead of gateway.exe. Stop that system service, then start the server and retry.",
				Fr: "${1} est occupé par System (PID 4, souvent IIS/HTTP.sys) au lieu de gateway.exe. Arrêtez ce service puis relancez le serveur.",
				Ru: "Адрес ${1} занят системным процессом System (PID 4, обычно IIS/HTTP.sys), а не gateway.exe. Остановите службу и запустите сервер снова.",
				Pt: "${1} está ocupada pelo System (PID 4, muitas vezes IIS/HTTP.sys) em vez de gateway.exe. Pare esse serviço, inicie o servidor e tente de novo.",
			},
		},

		{
			pattern: regexp.MustCompile(`^登录成功，但令牌缓存保存失败，本次运行仍可使用: (.*)$`),
			text: translation{
				En: "Signed in, though saving the session cache failed (usable for this run): ${1}",
				Fr: "Connexion réussie, mais échec de la sauvegarde du cache de session (valide pour cette session) : ${1}",
				Ru: "Вход выполнен, но не удалось сохранить кэш сеанса (доступно для текущего запуска): ${1}",
				Pt: "Conectado, mas falhou ao salvar o cache da sessão (vale só nesta execução): ${1}",
			},
		},
		{
			pattern: regexp.MustCompile(`^无法连接登录接口: (.*)$`),
			text: translation{
				En: "Cannot connect to sign-in endpoint: ${1}",
				Fr: "Impossible de joindre le point de connexion : ${1}",
				Ru: "Не удалось подключиться к точке входа: ${1}",
				Pt: "Não foi possível conectar ao endereço de login: ${1}",
			},
		},
		{
			pattern: regexp.MustCompile(`^证书不可信或服务器地址不匹配: (.*)$`),
			text: translation{
				En: "Untrusted certificate or server hostname mismatch: ${1}",
				Fr: "Certificat non approuvé ou adresse du serveur incompatible : ${1}",
				Ru: "Недоверенный сертификат или несовпадение адреса сервера: ${1}",
				Pt: "Certificado não confiável ou nome do servidor não confere: ${1}",
			},
		},
		{
			pattern: regexp.MustCompile(`^安装服务器证书失败: (.*)$`),
			text: translation{
				En: "Failed to install server certificate: ${1}",
				Fr: "Échec de l’installation du certificat serveur : ${1}",
				Ru: "Не удалось установить сертификат сервера: ${1}",
				Pt: "Falha ao instalar o certificado do servidor: ${1}",
			},
			post: func(lang string, match []string) string {
				t := translation{
					En: "Failed to install server certificate: ${1}",
					Fr: "Échec de l’installation du certificat serveur : ${1}",
					Ru: "Не удалось установить сертификат сервера: ${1}",
					Pt: "Falha ao instalar o certificado do servidor: ${1}",
				}.forLanguage(lang, match[0])
				return strings.ReplaceAll(t, "${1}", Text(lang, match[1]))
			},
		},
		{
			pattern: regexp.MustCompile(`^账号或密码错误: (.*)$`),
			text: translation{
				En: "Incorrect account or password: ${1}",
				Fr: "Compte ou mot de passe incorrect : ${1}",
				Ru: "Неверный аккаунт или пароль: ${1}",
				Pt: "Conta ou senha incorreta: ${1}",
			},
		},
		{
			pattern: regexp.MustCompile(`^登录接口返回 HTTP ([0-9]+)(.*)$`),
			text: translation{
				En: "Sign-in endpoint returned HTTP ${1}${2}",
				Fr: "Le serveur de connexion a renvoyé HTTP ${1}${2}",
				Ru: "Сервер входа вернул HTTP ${1}${2}",
				Pt: "O endereço de login retornou HTTP ${1}${2}",
			},
		},
		{
			pattern: regexp.MustCompile(`^服务器地址无效: (.*)$`),
			text: translation{
				En: "Invalid server address: ${1}",
				Fr: "Adresse serveur invalide : ${1}",
				Ru: "Недопустимый адрес сервера: ${1}",
				Pt: "Endereço de servidor inválido: ${1}",
			},
		},
		{
			pattern: regexp.MustCompile(`^远程配置获取失败: (.*)$`),
			text: translation{
				En: "Failed to fetch remote configuration: ${1}",
				Fr: "Échec de récupération de la configuration distante : ${1}",
				Ru: "Не удалось загрузить удалённую конфигурацию: ${1}",
				Pt: "Falha ao buscar a configuração remota: ${1}",
			},
		},
		{
			pattern: regexp.MustCompile(`^远程配置验证失败: (.*)$`),
			text: translation{
				En: "Remote configuration verification failed: ${1}",
				Fr: "Échec de validation de la configuration distante : ${1}",
				Ru: "Ошибка проверки удалённой конфигурации: ${1}",
				Pt: "Falha na verificação da configuração remota: ${1}",
			},
		},
		{
			pattern: regexp.MustCompile(`^(.*)，请重新登录$`),
			text: translation{
				En: "${1}. Please sign in again.",
				Fr: "${1}. Veuillez vous reconnecter.",
				Ru: "${1}. Войдите снова.",
				Pt: "${1}. Entre de novo.",
			},
			post: func(lang string, match []string) string {
				t := translation{
					En: "${1}. Please sign in again.",
					Fr: "${1}. Veuillez vous reconnecter.",
					Ru: "${1}. Войдите снова.",
					Pt: "${1}. Entre de novo.",
				}.forLanguage(lang, match[0])
				return strings.ReplaceAll(t, "${1}", Text(lang, match[1]))
			},
		},

		{
			pattern: regexp.MustCompile(`^找不到 (.*)$`),
			text: translation{
				En: "Not found: ${1}",
				Fr: "Introuvable : ${1}",
				Ru: "Не найден: ${1}",
				Pt: "Não encontrado: ${1}",
			},
		},

		{
			pattern: regexp.MustCompile(`^api\.rf4game\.ru / \.com → (.*)$`),
			text: translation{
				En: "api.rf4game.ru / .com → ${1}",
				Fr: "api.rf4game.ru / .com → ${1}",
				Ru: "api.rf4game.ru / .com → ${1}",
				Pt: "api.rf4game.ru / .com → ${1}",
			},
		},
		{
			pattern: regexp.MustCompile(`^缺少 (api\.rf4game\.(?:ru|com))$`),
			text: translation{
				En: "Missing ${1}",
				Fr: "${1} manquant",
				Ru: "Отсутствует ${1}",
				Pt: "Falta ${1}",
			},
		},
		{
			pattern: regexp.MustCompile(`^(.*) 存在 ([0-9]+) 条重复映射（(.*)）$`),
			text: translation{
				En: "${1} has ${2} duplicate mappings (${3})",
				Fr: "${1} possède ${2} entrées en double (${3})",
				Ru: "Для ${1} найдено ${2} дублирующих записей (${3})",
				Pt: "${1} tem ${2} mapeamentos duplicados (${3})",
			},
		},
		{
			pattern: regexp.MustCompile(`^(.*) 指向 (.*)，应为 (.*)$`),
			text: translation{
				En: "${1} points to ${2}, expected ${3}",
				Fr: "${1} pointe vers ${2}, attendu ${3}",
				Ru: "${1} указывает на ${2}, ожидается ${3}",
				Pt: "${1} aponta para ${2}, o esperado é ${3}",
			},
		},
		{
			pattern: regexp.MustCompile(`^(.*)（应指向 (.*)）$`),
			text: translation{
				En: "${1} (should point to ${2})",
				Fr: "${1} (doit pointer vers ${2})",
				Ru: "${1} (должен указывать на ${2})",
				Pt: "${1} (deveria apontar para ${2})",
			},
			post: func(lang string, match []string) string {
				t := translation{
					En: "${1} (should point to ${2})",
					Fr: "${1} (doit pointer vers ${2})",
					Ru: "${1} (должен указывать на ${2})",
					Pt: "${1} (deveria apontar para ${2})",
				}.forLanguage(lang, match[0])
				t = strings.ReplaceAll(t, "${1}", translateJoinedList(lang, match[1], "；", "; "))
				return strings.ReplaceAll(t, "${2}", match[2])
			},
		},
		{
			pattern: regexp.MustCompile(`^恢复 hosts 需要管理员权限: (.*)$`),
			text: translation{
				En: "Administrator permission is required to restore Hosts: ${1}",
				Fr: "Les droits administrateur sont requis pour restaurer Hosts : ${1}",
				Ru: "Для восстановления Hosts требуются права администратора: ${1}",
				Pt: "É preciso permissão de administrador para restaurar o Hosts: ${1}",
			},
		},

		{
			pattern: regexp.MustCompile(`^已识别虚拟局域网段: (.*)（([^）]+)）$`),
			text: translation{
				En: "Virtual LAN subnet detected: ${1} (${2})",
				Fr: "Sous-réseau LAN virtuel détecté : ${1} (${2})",
				Ru: "Обнаружена подсеть виртуальной ЛВС: ${1} (${2})",
				Pt: "Sub-rede de LAN virtual detectada: ${1} (${2})",
			},
			post: func(lang string, match []string) string {
				t := translation{
					En: "Virtual LAN subnet detected: ${1} (${2})",
					Fr: "Sous-réseau LAN virtuel détecté : ${1} (${2})",
					Ru: "Обнаружена подсеть виртуальной ЛВС: ${1} (${2})",
					Pt: "Sub-rede de LAN virtual detectada: ${1} (${2})",
				}.forLanguage(lang, match[0])
				t = strings.ReplaceAll(t, "${1}", Text(lang, match[1]))
				return strings.ReplaceAll(t, "${2}", match[2])
			},
		},
		{
			pattern: regexp.MustCompile(`^目标使用自定义端口 ([0-9]+)，启动游戏时将自动启用本机 443 代理转发至 (.*)$`),
			text: translation{
				En: "Target uses custom port ${1}; local 443 proxy will forward to ${2} on launch.",
				Fr: "La cible utilise le port personnalisé ${1} ; le proxy local 443 redirigera vers ${2} au lancement.",
				Ru: "Цель использует порт ${1}; при запуске локальный прокси 443 перенаправит на ${2}.",
				Pt: "O destino usa a porta personalizada ${1}; o proxy local 443 encaminha para ${2} ao iniciar.",
			},
		},
	}
}
