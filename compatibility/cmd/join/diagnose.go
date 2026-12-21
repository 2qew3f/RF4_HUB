package main

// 内置连接诊断（--diagnose）。
//
// 只读检查登录链路上的关键环节：打包地址、服务器连通性、hosts/DNS、证书、
// 本机 443 代理、游戏与客户端 DLL。输出分项结论，并把同样的内容写一份
// RF4诊断报告.txt，玩家直接回传即可。

import (
	"crypto/tls"
	"encoding/json"
	"fmt"
	"net"
	"os"
	"os/exec"
	"path/filepath"
	"strconv"
	"strings"
	"syscall"
	"time"
)

const (
	diagnoseReportName  = "RF4诊断报告.txt"
	attachParentProcess = ^uintptr(0)
)

var (
	procSetConsoleOutputCP = modKernel.NewProc("SetConsoleOutputCP")
	procAttachConsole      = modKernel.NewProc("AttachConsole")
	procAllocConsole       = modKernel.NewProc("AllocConsole")
)

type diagOptions struct {
	Args     []string
	Progress func(diagItem)
}

type diagnoseSummary struct {
	ServerAddr string
	Items      []diagItem
	Fails      int
	Warns      int
	Report     string
	ReportPath string
	SaveErr    error
}

func (s diagnoseSummary) Conclusion() string {
	switch {
	case s.Fails > 0:
		return joinTextf("发现 %d 个阻断性问题、%d 个待修复项（详见下方 [失败]）。", s.Fails, s.Warns)
	case s.Warns > 0:
		return joinTextf("没有阻断性问题，有 %d 个待修复项（多数在 RF4 Hub 中重新启动当前环境后会自动处理）。", s.Warns)
	default:
		return joinText("各项检查正常。")
	}
}

type diagItem struct {
	level string // ok / warn / fail / info
	text  string
}

func (d diagItem) String() string {
	var prefix string
	switch d.level {
	case "ok":
		prefix = "[正常]"
	case "warn":
		prefix = "[注意]"
	case "fail":
		prefix = "[失败]"
	default:
		prefix = "[信息]"
	}
	return joinText(prefix) + " " + joinText(d.text)
}

// diagnoseRequested 由文件名或参数决定是否进入诊断模式。
func diagnoseRequested() bool {
	for _, arg := range os.Args[1:] {
		if arg == "--diagnose" || arg == "--diag" {
			return true
		}
	}
	base := strings.ToLower(filepath.Base(os.Args[0]))
	return strings.Contains(base, "诊断") || strings.Contains(base, "diagnose") || strings.Contains(base, "doctor")
}

// ensureDiagnoseConsole 在 -H=windowsgui 下运行 `--diagnose` 时附着或分配控制台。
func ensureDiagnoseConsole() bool {
	if st, err := os.Stdout.Stat(); err == nil && st.Mode()&os.ModeCharDevice == 0 {
		return false
	}
	allocated := false
	if r, _, _ := procAttachConsole.Call(attachParentProcess); r == 0 {
		if r2, _, _ := procAllocConsole.Call(); r2 != 0 {
			allocated = true
		}
	}
	if f, err := os.OpenFile("CONOUT$", os.O_WRONLY, 0); err == nil {
		os.Stdout = f
		os.Stderr = f
	}
	if f, err := os.OpenFile("CONIN$", os.O_RDONLY, 0); err == nil {
		os.Stdin = f
	}
	return allocated
}

func runDiagnose() int {
	allocated := ensureDiagnoseConsole()
	procSetConsoleOutputCP.Call(65001) // 控制台按 UTF-8 输出中文

	fmt.Println(joinText("RF4 诊断工具"))
	fmt.Println()

	summary := collectDiagnose(diagOptions{
		Args: os.Args[1:],
		Progress: func(item diagItem) {
			fmt.Println(item.String())
		},
	})

	fmt.Println()
	fmt.Println(joinText("结论")+":", summary.Conclusion())
	if summary.SaveErr != nil {
		fmt.Println(joinText("报告保存失败")+":", summary.SaveErr)
	} else {
		fmt.Println(joinText("报告已保存")+":", summary.ReportPath)
	}
	fmt.Println(joinTextf("如仍有问题，请把本报告和同目录的 %s 一起发回。", logFileName))
	if allocated {
		fmt.Print("\n" + joinText("按回车键退出…"))
		fmt.Scanln()
	}

	if summary.Fails > 0 {
		return 1
	}
	return 0
}

func collectDiagnose(opts diagOptions) diagnoseSummary {
	var items []diagItem
	add := func(level, format string, args ...any) {
		item := diagItem{level: level, text: fmt.Sprintf(format, args...)}
		items = append(items, item)
		if opts.Progress != nil {
			opts.Progress(item)
		}
	}

	add("info", "时间: %s", time.Now().Format("2006-01-02 15:04:05"))
	add("info", "系统: %s", osVersion())
	add("info", "程序: %s", exeInfo())
	if isElevated() {
		add("info", "权限: 管理员")
	} else {
		add("info", "权限: 普通用户（RF4 Hub 写 hosts、装证书时会弹一次 UAC）")
	}
	logTailInfo(add)

	localCfg, cfgPath := loadConfig()
	cfg := localCfg
	overrides, overrideErr := parseRuntimeOverrides(opts.Args)
	var resolved runtimeConfig
	if overrideErr != nil {
		add("fail", "运行时配置参数无效: %v", overrideErr)
	} else {
		resolved, overrideErr = newRuntimeResolver().resolve(localCfg, overrides, false)
		if overrideErr != nil {
			add("fail", "运行时配置解析失败: %v", overrideErr)
		} else {
			cfg, cfgPath = resolved.Config, resolved.Path
		}
	}
	s := resolved.Sources
	diagMode := detectConnMode(canonicalServer(cfg.Host, cfg.Port))
	skipEndpoint := overrideErr != nil
	if !skipEndpoint {
		if diagMode == connModeLAN {
			add("info", "诊断模式: 局域网（目标 %s:%d）", cfg.Host, cfg.Port)
		} else {
			add("info", "诊断模式: 本地（目标 %s:%d）", cfg.Host, cfg.Port)
			hostLANNotes(parseServerConfigSummary(pickServerConfigPathFor(cfgPath, resolveServerBinDir(exeDir()))), add)
		}
		add("info", "生效地址: %s:%d（区域 %s）", cfg.Host, cfg.Port, cfg.Region)
		add("info", "配置来源: host=%s port=%s region=%s cert=%s", s.Host, s.Port, s.Region, s.Cert)
		add("info", "配置引导: source=%s key_source=%s url=%s key_id=%s", s.Bootstrap, s.Key, s.RemoteURL, s.KeyID)
		if s.Warning != "" {
			add("warn", "配置回退: %s", s.Warning)
		}
	}
	if !skipEndpoint && isLoopbackHost(cfg.Host) {
		add("info", "地址是本机回环（%s）：这是本地模式，只有这台电脑上跑着服务端时才连得上", cfg.Host)
	}
	var plan connectionPlan
	var owner443 port443Owner
	var owner443Checked bool
	getOwner443 := func(targetIP string) port443Owner {
		if !owner443Checked {
			owner443 = probePort443Owner(targetIP)
			owner443Checked = true
		}
		return owner443
	}
	// 远端连接验证成功前不建议修改本机映射或装入可能属于上一个房主的证书。
	canFixEndpoint := diagMode != connModeLAN
	if overrideErr != nil {
		add("info", "地址无效，跳过连通性、Hosts 和证书检查")
	} else if hostErr := validateLocalOrLANHost(cfg.Host); hostErr != nil {
		add("fail", "%v", hostErr)
	} else {
		ip, ipErr := resolveHostIP(cfg.Host)
		if ipErr != nil {
			add("fail", "解析服务器地址失败: %v", ipErr)
		} else if ipGuardErr := validateLocalOrLANResolvedIP(cfg.Host, ip); ipGuardErr != nil {
			add("fail", "%v", ipGuardErr)
		} else {
			plan = connectionPlanForIP(ip, cfg.Port, localInterfaceIPs())
			add("info", "服务器 IP: %s", plan.IP)
			if isLAN, netLabel := classifyLANNetwork(ip); isLAN && !ip.IsLoopback() && netLabel != "局域网内网" {
				add("info", "已识别虚拟局域网段: %s（%s）", netLabel, ip.String())
			}
			if cfg.Port != 443 {
				add("info", "目标使用自定义端口 %d，启动游戏时将自动启用本机 443 代理转发至 %s:%d", cfg.Port, plan.IP, cfg.Port)
			}
			if plan.Local {
				add("info", "目标是本机地址，客户端将使用本机网关连接")
			}
			addr := net.JoinHostPort(plan.IP, strconv.Itoa(cfg.Port))
			failHint := fmt.Sprintf("无法连接本地服务端 %s（请确认本机服务端已启动）", addr)
			if diagMode == connModeLAN && plan.Local {
				add("warn", "目标 %s 是本机网卡地址。加入他人房间请填房主在同一组网工具中的 IP。", addr)
			}
			occupiedByOther := false
			if !plan.UseProxy && plan.Local && cfg.Port == 443 {
				o := getOwner443(plan.IP)
				if o.Listening && !o.IsServer {
					occupiedByOther = true
					var detail string
					if o.PID == 4 {
						detail = fmt.Sprintf("%s 当前被系统进程 System (PID 4，常见为 IIS/HTTP.sys) 占用，并非服务端 gateway.exe；请先停止相关系统服务后再启动服务端重试", addr)
					} else {
						detail = fmt.Sprintf("%s 当前被 %s (PID %d) 占用，并非服务端 gateway.exe；请先杀掉该进程（taskkill /F /PID %d）后再启动服务端重试", addr, o.ProcName, o.PID, o.PID)
					}
					add("fail", "%s", detail)
				}
			}
			if !occupiedByOther {
				started := time.Now()
				conn, err := net.DialTimeout("tcp", addr, 3*time.Second)
				if err != nil {
					if diagMode == connModeLAN {
						failHint = lanDialFailure(addr, plan.Local, err)
					}
					add("fail", "连接 %s 失败: %v（请检查本机或局域网防火墙是否放行 %d）", addr, err, cfg.Port)
					add("info", "%s", failHint)
				} else {
					ms := time.Since(started).Milliseconds()
					add("ok", "连接 %s 成功（%d ms）", addr, ms)
					if diagMode == connModeLAN {
						add("info", "本机出口 %s → %s", conn.LocalAddr(), conn.RemoteAddr())
						if gatewayTLSErr := checkGatewayTLS(conn, cfg); gatewayTLSErr != nil {
							hint := gatewayErrorHint(gatewayTLSErr)
							if hint == "" {
								hint = "请确认端口对应房主的 HTTPS 登录网关。"
							}
							detail := addr + " TCP 已连通，TLS 失败。" + hint
							add("fail", "%s (%v)", detail, gatewayTLSErr)
						} else {
							canFixEndpoint = true
							detail := fmt.Sprintf("已连通局域网服务端 %s（延迟 %d ms），TLS 校验通过", addr, ms)
							add("ok", "%s", detail)
						}
					}
					conn.Close()
				}
			}
		}
	}

	if overrideErr != nil {
		canFixEndpoint = false
	} else if diagMode == connModeLAN && plan.HostsIP == "127.0.0.1" {
		add("info", "局域网反代模式（目标 %s:%d），启动游戏时将自动配置本地代理映射", cfg.Host, cfg.Port)
	} else if plan.IP == "" {
		add("warn", "服务器地址解析失败，暂无法核对 hosts 映射")
	} else if !canFixEndpoint {
		add("info", "尚未验证房主网关，保留当前 Hosts 映射")
	} else {
		wantIP := plan.HostsIP
		add("info", "客户端固定访问 %s:443，hosts 应指向 %s", rf4HostRU, wantIP)
		hostsOK, notes := inspectHostsFile(wantIP)
		if hostsOK {
			add("ok", "hosts 映射正确")
		} else {
			add("warn", "hosts 映射不正确: %s（在 RF4 Hub 中启动游戏时会自动提权修正）", strings.Join(notes, "；"))
		}
		dnsGot := ""
		if os.Getenv("RF4_HUB_LOCAL_ONLY") == "1" {
			add("info", "本地资源模式仅检查 Hosts 文件，跳过 DNS 查询")
		} else if ips, err := net.LookupIP(rf4HostRU); err != nil {
			add("warn", "系统解析 %s 失败: %v", rf4HostRU, err)
		} else if len(ips) > 0 {
			dnsGot = ips[0].String()
			if dnsGot != wantIP {
				add("warn", "系统解析 %s = %s，与 hosts 期望的 %s 不一致（可能有 DNS 缓存或安全软件拦截）", rf4HostRU, dnsGot, wantIP)
			} else {
				add("ok", "系统解析 %s → %s", rf4HostRU, dnsGot)
			}
		}
	}

	var certThumb string
	if !skipEndpoint {
		cert, certErr := configCertificate(cfg)
		switch {
		case certErr != nil && strings.TrimSpace(packagedCertB64) != "":
			add("warn", "证书不可用（%v），内置证书也无法使用", certErr)
		case certErr != nil:
			add("fail", "证书文件不可用: %v（%s）", certErr, cfg.Cert)
		default:
			certThumb = certSHA1(cert)
			left := time.Until(cert.NotAfter)
			switch {
			case left <= 0:
				add("fail", "证书已过期: %s，请检查远程配置或重新签发服务端证书", cert.NotAfter.Format("2006-01-02"))
			case left < 30*24*time.Hour:
				add("warn", "证书即将到期: %s（剩 %d 天）", cert.NotAfter.Format("2006-01-02"), int(left.Hours()/24))
			default:
				add("ok", "证书有效: 到期 %s", cert.NotAfter.Format("2006-01-02"))
			}
			if certInStore(certThumb) {
				add("ok", "证书已安装到「受信任的根证书颁发机构」")
			} else if !canFixEndpoint {
				add("info", "尚未验证房主网关，跳过证书安装建议")
			} else {
				add("warn", "证书未安装到受信任根存储（在 RF4 Hub 中启动游戏时会自动安装）")
			}
		}
	}
	activeCache, primaryCache, primaryErr, cacheWritable := resolveRuntimeCacheInfo()
	add("info", "证书与配置缓存目录: %s", activeCache)
	if !cacheWritable {
		add("fail", "证书/配置缓存目录不可写（%s）: %v", activeCache, primaryErr)
	} else if primaryErr != nil && !strings.EqualFold(activeCache, primaryCache) {
		add("warn", "默认缓存目录不可写（%s: %v），已自动回退到 %s", primaryCache, primaryErr, activeCache)
	}

	switch {
	case plan.IP == "":
		if diagMode == connModeLocal {
			add("warn", "服务器地址解析失败，无法判断是否需要本机 443 反代")
		}
	case plan.UseProxy:
		o := getOwner443(plan.HostsIP)
		if o.Listening {
			if o.IsProxy || probePort443TLS(certThumb) == "ours" {
				add("ok", "本机登录代理正在运行（127.0.0.1:443 → %s:%d，PID %d）", plan.ProxyHost, cfg.Port, o.PID)
			} else {
				add("fail", "%s", formatPort443ConflictReport(o, true))
			}
		} else {
			switch probePort443TLS(certThumb) {
			case "ours":
				add("ok", "本机登录代理正在运行（127.0.0.1:443 → %s:%d）", plan.ProxyHost, cfg.Port)
			case "other":
				add("fail", "本机 443 被其他未知程序占用，登录代理无法启动；请在任务管理器排查并杀掉占用 443 的进程后重试")
			default:
				add("warn", "本机 443 当前没有监听：在 RF4 Hub 中启动游戏后才会起代理；如果启动后还是连不上，请把日志一并发回")
			}
		}
	case diagMode == connModeLAN:
		add("info", "局域网模式直连目标 443（%s），无需检测本机 443 端口", plan.IP)
	case !plan.Local:
		add("ok", "目标是远端 443，客户端直连 %s，无需占用本机 443", plan.IP)
	default:
		addr := net.JoinHostPort(plan.IP, "443")
		o := getOwner443(plan.IP)
		switch {
		case o.Listening && o.IsServer:
			detail := fmt.Sprintf("本机 443 已由服务端 %s (PID %d) 正常监听", o.ProcName, o.PID)
			if o.ExePath != "" {
				add("ok", "%s（%s）", detail, o.ExePath)
			} else {
				add("ok", "%s", detail)
			}
		case o.Listening:
			add("fail", "%s", formatPort443ConflictReport(o, false))
		default:
			if conn, err := net.DialTimeout("tcp", addr, 800*time.Millisecond); err != nil {
				add("fail", "本机 443 未监听（%s 无法连接）：请先在 RF4 Hub 中启动当前环境，等待服务端 gateway.exe 就绪", addr)
			} else {
				conn.Close()
				if probePort443TLS(certThumb) == "ours" {
					add("ok", "本机网关 %s 正在监听，无需启动 443 反代", addr)
				} else {
					add("fail", "本机 443 正被其他未知程序占用，并非服务端 gateway.exe；请在任务管理器排查并杀掉占用 443 的进程后重试")
				}
			}
		}
	}

	game := cfg.GamePath
	if quickIsGameExe(game) {
		add("ok", "游戏可执行文件: %s", game)
	} else if found := findGame(); found != "" {
		add("warn", "配置里的游戏路径不可用（%q），自动查到 %s；在 RF4 Hub 中重新选择游戏目录后会保存", game, found)
		game = found
	} else {
		add("fail", "找不到 rf4_x64.exe：请在 RF4 Hub 的「我的环境」中选择包含该文件的游戏目录")
		game = ""
	}
	running := gameRunning()
	if game != "" {
		if step, err := checkClientDLL(game, false); err != nil {
			add("fail", "客户端 DLL 检查失败: %v", err)
		} else if step == nil {
			add("ok", "GameAssembly.dll 为原始版本")
		} else {
			add("warn", "GameAssembly.dll 被第三方登录器改过，RF4 Hub 启动游戏时会自动备份并还原（需要先退出游戏）")
		}
	}
	if running {
		add("warn", "游戏正在运行：涉及 DLL 还原时需要先退出游戏")
	}

	add("info", "配置文件: %s", cfgPath)
	if raw, err := os.ReadFile(cfgPath); err != nil {
		if os.IsNotExist(err) {
			add("info", "未发现本地 join.json，当前使用 RF4 Hub 内置配置")
		} else {
			add("warn", "读不到配置文件（%v），RF4 Hub 会使用内置默认配置", err)
		}
	} else {
		var parsed config
		if err := json.Unmarshal([]byte(strings.TrimPrefix(string(raw), "\ufeff")), &parsed); err != nil {
			add("warn", "配置文件格式损坏，RF4 Hub 会自动还原")
		} else if issue := validateConfigContent(parsed); issue != "" {
			add("warn", "配置文件内容异常（%s），RF4 Hub 会自动还原", issue)
		} else {
			add("ok", "配置文件正常")
		}
	}

	fails, warns := 0, 0
	for _, item := range items {
		switch item.level {
		case "fail":
			fails++
		case "warn":
			warns++
		}
	}
	report := renderDiagnoseReport(items, fails, warns)
	reportPath, saveErr := writeDiagnoseReport(report)
	serverAddr := canonicalServer(cfg.Host, cfg.Port)
	if skipEndpoint {
		serverAddr = ""
	}
	return diagnoseSummary{
		Items:      items,
		Fails:      fails,
		Warns:      warns,
		Report:     report,
		ReportPath: reportPath,
		SaveErr:    saveErr,
		ServerAddr: serverAddr,
	}
}

// port443State 判断本机 443 的监听者：ours（本包代理）/ other（被占用）/ none（没人监听）。
func port443State(certThumb string) string {
	conn, err := net.DialTimeout("tcp", "127.0.0.1:443", 800*time.Millisecond)
	if err != nil {
		return "none"
	}
	defer conn.Close()
	_ = conn.SetDeadline(time.Now().Add(2 * time.Second))
	tconn := tls.Client(conn, &tls.Config{InsecureSkipVerify: true, ServerName: rf4HostRU})
	if err := tconn.Handshake(); err != nil {
		return "other"
	}
	peers := tconn.ConnectionState().PeerCertificates
	if len(peers) == 0 {
		return "other"
	}
	gotThumb := certSHA1(peers[0])
	if certThumb != "" && strings.EqualFold(gotThumb, certThumb) {
		return "ours"
	}
	if crtPath, _, err := proxyCertPaths(); err == nil {
		if proxyCert, err := readCertificate(crtPath); err == nil && strings.EqualFold(gotThumb, certSHA1(proxyCert)) {
			return "ours"
		}
	}
	return "other"
}

func gameRunning() bool {
	cmd := exec.Command("tasklist.exe", "/FI", "IMAGENAME eq rf4_x64.exe", "/NH")
	cmd.SysProcAttr = &syscall.SysProcAttr{HideWindow: true}
	out, err := cmd.Output()
	return err == nil && strings.Contains(strings.ToLower(string(out)), "rf4_x64.exe")
}

func isLoopbackHost(host string) bool {
	h := strings.ToLower(strings.Trim(strings.TrimSpace(host), "[]"))
	return h == "localhost" || net.ParseIP(h).IsLoopback()
}

// logTailInfo 记录启动器日志位置，方便判断启动器最后一次运行到哪一步。
func logTailInfo(add func(level, format string, args ...any)) {
	path := filepath.Join(exeDir(), logFileName)
	if st, err := os.Stat(path); err == nil {
		add("info", "连接组件日志: %s（最后修改 %s，%d 字节）", path, st.ModTime().Format("2006-01-02 15:04:05"), st.Size())
	} else {
		add("info", "连接组件日志: 未找到（说明连接组件还没在这台电脑上运行过）")
	}
}

func renderDiagnoseReport(items []diagItem, fails, warns int) string {
	var b strings.Builder
	b.WriteString(joinText("RF4 诊断报告") + "\n")
	b.WriteString(joinText("生成时间") + ": " + time.Now().Format("2006-01-02 15:04:05") + "\n")
	b.WriteString(joinText("系统") + ": " + osVersion() + "\n")
	b.WriteString(joinText("程序") + ": " + exeInfo() + "\n")
	b.WriteString(strings.Repeat("-", 48) + "\n")
	for _, item := range items {
		b.WriteString(item.String() + "\n")
	}
	b.WriteString(strings.Repeat("-", 48) + "\n")
	b.WriteString(joinText("结论") + ": " + joinTextf("阻断性问题 %d 个，待修复项 %d 个", fails, warns) + "\n")
	return b.String()
}

func writeDiagnoseReport(text string) (string, error) {
	candidates := []string{filepath.Join(exeDir(), diagnoseReportName)}
	if cache, err := os.UserCacheDir(); err == nil {
		candidates = append(candidates, filepath.Join(cache, logFallbackDir, diagnoseReportName))
	}
	for _, path := range candidates {
		if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
			continue
		}
		if err := os.WriteFile(path, []byte(text), 0o644); err == nil {
			return path, nil
		}
	}
	return "", fmt.Errorf("exe 同目录与 %%LOCALAPPDATA%% 都不可写")
}

const (
	connModeLocal = iota
	connModeLAN
)

func detectConnMode(serverText string) int {
	raw := strings.TrimSpace(serverText)
	if raw == "" {
		return connModeLocal
	}
	host := raw
	if parsed, _, _, err := normalizeServerInput(raw, 443); err == nil {
		host = parsed
	}
	if isLoopbackHost(host) {
		return connModeLocal
	}
	return connModeLAN
}
