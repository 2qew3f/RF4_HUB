//go:build windows

package main

import (
	"crypto/sha256"
	"encoding/base64"
	"encoding/hex"
	"encoding/json"
	"errors"
	"os"
	"os/exec"
	"path/filepath"
	"strings"
	"testing"
	"time"
	"unicode/utf8"

	"golang.org/x/sys/windows"
)

func TestConfigPathUsesCacheWhenNoSidecar(t *testing.T) {
	exe := t.TempDir()
	cache := t.TempDir()
	wantCache := filepath.Join(cache, "join.json")
	if got := configPathFor(exe, cache); got != wantCache {
		t.Fatalf("无旁注 join.json 时应回退缓存路径: got=%q want=%q", got, wantCache)
	}
	sidecar := filepath.Join(exe, "join.json")
	if err := os.WriteFile(sidecar, []byte("{}"), 0o644); err != nil {
		t.Fatal(err)
	}
	if got := configPathFor(exe, cache); got != sidecar {
		t.Fatalf("存在旁注 join.json 时应优先读取: got=%q want=%q", got, sidecar)
	}
}

func TestEnsureConfigFileAllowsMissingSingleExe(t *testing.T) {
	dir := t.TempDir()
	path := filepath.Join(dir, "join.json")
	if step := ensureConfigFile(path); step != nil {
		t.Fatalf("单文件模式下缺失 join.json 不应触发还原: %+v", step)
	}
	if _, err := os.Stat(path); !os.IsNotExist(err) {
		t.Fatalf("缺失 join.json 时不应主动创建文件: err=%v", err)
	}
}

func TestPackagedDefaultsDecodesGamePathB64(t *testing.T) {
	orig := packagedGamePathB64
	t.Cleanup(func() { packagedGamePathB64 = orig })

	want := `D:\Games\RussianFishing4\rf4_x64.exe`
	packagedGamePathB64 = base64.StdEncoding.EncodeToString([]byte(want))
	cfg := packagedDefaults()
	if cfg.GamePath != want {
		t.Fatalf("GamePath = %q, want %q", cfg.GamePath, want)
	}
}

func TestIconFilesExistAndValidHeader(t *testing.T) {
	ico, err := os.ReadFile("icon.ico")
	if err != nil {
		t.Fatalf("读取 icon.ico 失败: %v", err)
	}
	if len(ico) < 22 || ico[0] != 0 || ico[1] != 0 || ico[2] != 1 || ico[3] != 0 {
		t.Fatalf("icon.ico 文件头非法: len=%d", len(ico))
	}
	count := int(ico[4]) | int(ico[5])<<8
	if count < 5 {
		t.Fatalf("icon.ico 分辨率条目不足: count=%d", count)
	}

	syso, err := os.ReadFile("rsrc_windows_amd64.syso")
	if err != nil {
		t.Fatalf("读取 rsrc_windows_amd64.syso 失败: %v", err)
	}
	if len(syso) < 60 || syso[0] != 0x64 || syso[1] != 0x86 {
		t.Fatalf("rsrc_windows_amd64.syso 非有效 AMD64 COFF 头: len=%d", len(syso))
	}
}

func TestStandaloneHostValidation(t *testing.T) {
	for _, anyHost := range []string{"8.8.8.8", "47.92.1.1", "play.example.com", "0.0.0.0"} {
		if err := validateLocalOrLANHost(anyHost); err != nil {
			t.Fatalf("validateLocalOrLANHost(%q) 不应再被公网门禁拒绝: err=%v", anyHost, err)
		}
		// planConnection 会做真实 DNS 解析：公网门禁已摘除，但解析不到的域名
		// 仍应报「解析失败」——那是网络事实，不是策略拒绝，两者不能混为一谈。
		if _, err := planConnection(anyHost, 443); err != nil &&
			strings.Contains(err.Error(), "禁止连接公网") {
			t.Fatalf("planConnection(%q) 不应再被公网门禁拦截: err=%v", anyHost, err)
		}
	}

	// 空地址是唯一的硬性拒绝项：没有主机就无从连接。

	for _, empty := range []string{"", "   ", " [] "} {
		if err := validateLocalOrLANHost(empty); err == nil {
			t.Fatalf("validateLocalOrLANHost(%q) 应拒绝空地址", empty)
		}
	}

	for _, okHost := range []string{"127.0.0.1", "localhost", "192.168.1.10", "10.0.0.8", "172.16.5.2"} {
		if err := validateLocalOrLANHost(okHost); err != nil {
			t.Fatalf("validateLocalOrLANHost(%q) 应放行本地/局域网地址: err=%v", okHost, err)
		}
	}
}

func TestSelectWritableCacheDirFallsBackWhenPrimaryBlocked(t *testing.T) {
	base := t.TempDir()
	fakeExe := filepath.Join(base, "exe")
	fakeLocalAppData := filepath.Join(base, "localappdata")
	fakeTemp := filepath.Join(base, "temp")
	if err := os.MkdirAll(fakeLocalAppData, 0o755); err != nil {
		t.Fatal(err)
	}
	// 用同名普通文件占住默认 rf4-join 目录路径，模拟主缓存目录不可写
	blockedPrimary := filepath.Join(fakeLocalAppData, "rf4-join")
	if err := os.WriteFile(blockedPrimary, []byte("blocked"), 0o644); err != nil {
		t.Fatal(err)
	}

	selected, primary, primaryErr, writable := selectWritableCacheDir(fakeExe, fakeLocalAppData, fakeTemp)
	wantFallback := filepath.Join(fakeLocalAppData, "rf4-join-user")
	if !writable || primaryErr == nil {
		t.Fatalf("主缓存目录被阻塞时应探测失败并成功回退: writable=%v primaryErr=%v", writable, primaryErr)
	}
	if primary != blockedPrimary || selected != wantFallback {
		t.Fatalf("缓存回退目录不符: selected=%q want=%q primary=%q", selected, wantFallback, primary)
	}

	t.Setenv("LOCALAPPDATA", fakeLocalAppData)
	t.Setenv("TEMP", fakeTemp)
	written, err := writeRuntimeFileWithFallback("test.crt", []byte("CERTDATA"), filepath.Join(blockedPrimary, "test.crt"))
	if err != nil {
		t.Fatalf("主路径不可写时应自动写入回退路径: err=%v", err)
	}
	wantWritten := filepath.Join(wantFallback, "test.crt")
	if written != wantWritten {
		t.Fatalf("写入路径不符: got=%q want=%q", written, wantWritten)
	}
}

func TestDecodeConsoleOutputHandlesGBKAndUTF8(t *testing.T) {
	if got := decodeConsoleOutput([]byte("受信任的根证书颁发机构\r\n")); got != "受信任的根证书颁发机构" {
		t.Fatalf("UTF-8 解码被破坏: got=%q", got)
	}
	// CP936 (GBK): "拒绝访问"
	gbkBytes := []byte{0xBE, 0xDC, 0xBE, 0xF8, 0xB7, 0xC3, 0xCE, 0xCA, 0x0D, 0x0A}
	got := decodeConsoleOutput(gbkBytes)
	if got == "" || !utf8.ValidString(got) {
		t.Fatalf("非 UTF-8 控制台字节解码结果必须是有效 UTF-8: got=%q", got)
	}
}

func TestWriteGameSessionClearsReadOnlyAndApplySessionGuardsTarget(t *testing.T) {
	appData := t.TempDir()
	t.Setenv("APPDATA", appData)

	sessionPath := gameSessionPath("CN", appData)
	if err := os.MkdirAll(filepath.Dir(sessionPath), 0o755); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(sessionPath, []byte(`{"login":"old","language":"zh"}`), 0o644); err != nil {
		t.Fatal(err)
	}
	p16, err := windows.UTF16PtrFromString(sessionPath)
	if err != nil {
		t.Fatal(err)
	}
	if err := windows.SetFileAttributes(p16, windows.FILE_ATTRIBUTE_READONLY); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() {
		clearFileReadOnly(sessionPath)
	})

	now := time.Now()
	sess := launcherSession{
		Login:      "angler",
		Logintoken: "new-token-123",
		ExpiresAt:  now.Add(time.Hour).Unix(),
	}
	if err := writeGameSession("CN", sess, now); err != nil {
		t.Fatalf("只读 Session.dat 应自动清属性并写入成功: %v", err)
	}
	written, err := os.ReadFile(sessionPath)
	if err != nil {
		t.Fatal(err)
	}
	if !strings.Contains(string(written), `"login": "angler"`) || !strings.Contains(string(written), `"new-token-123"`) || !strings.Contains(string(written), `"language": "zh"`) {
		t.Fatalf("Session.dat 更新后内容不符:\n%s", string(written))
	}

	// 内容完全一致时应走快速跳过路径，即使文件再次被设为只读也无需改写或触发提权
	if err := windows.SetFileAttributes(p16, windows.FILE_ATTRIBUTE_READONLY); err != nil {
		t.Fatal(err)
	}
	if err := writeGameSession("CN", sess, now); err != nil {
		t.Fatalf("内容一致时 writeGameSession 应直接返回 nil: %v", err)
	}
	clearFileReadOnly(sessionPath)

	if !isAllowedSessionTarget(sessionPath) {
		t.Fatalf("应放行 CN Session.dat 路径: %s", sessionPath)
	}
	if !isAllowedSessionTarget(gameSessionPath("EN", appData)) {
		t.Fatalf("应放行 Steam Session.dat 路径")
	}
	for _, bad := range []string{`C:\Windows\System32\drivers\etc\hosts`, `C:\Temp\Session.dat`} {
		if isAllowedSessionTarget(bad) {
			t.Fatalf("不应允许写入非游戏会话路径: %s", bad)
		}
	}

	staging := filepath.Join(t.TempDir(), "staging.dat")
	if err := os.WriteFile(staging, []byte(`{"login":"stage"}`+"\n"), 0o644); err != nil {
		t.Fatal(err)
	}
	if err := windows.SetFileAttributes(p16, windows.FILE_ATTRIBUTE_READONLY); err != nil {
		t.Fatal(err)
	}
	if err := applyGameSessionFile(sessionPath, staging); err != nil {
		t.Fatalf("applyGameSessionFile 应清只读并写入成功: %v", err)
	}
	if _, err := os.Stat(staging); !os.IsNotExist(err) {
		t.Fatalf("applyGameSessionFile 成功后应删除临时 staging 文件: err=%v", err)
	}
}

func TestMonitorGameStartupAndExitHint(t *testing.T) {
	exitErr := exec.Command("cmd.exe", "/c", "exit 7").Run()
	ch1 := make(chan error, 1)
	ch1 <- exitErr
	exited, code, handoff := monitorGameStartup(nil, ch1, time.Second, func() bool { return false })
	if !exited || code != 7 || handoff {
		t.Fatalf("立即以 exit 7 退出判定不符: exited=%v code=%d handoff=%v", exited, code, handoff)
	}

	ch2 := make(chan error, 1)
	ch2 <- nil
	exited, code, handoff = monitorGameStartup(nil, ch2, time.Second, func() bool { return true })
	if !exited || code != 0 || !handoff {
		t.Fatalf("退出码 0 且检测到新进程接管时应判定为 handoff: exited=%v code=%d handoff=%v", exited, code, handoff)
	}

	ch3 := make(chan error, 1)
	exited, _, _ = monitorGameStartup(nil, ch3, 30*time.Millisecond, func() bool { return false })
	if exited {
		t.Fatalf("超时窗口内未退出应判定为正常运行")
	}

	profile := t.TempDir()
	logPath := filepath.Join(profile, "AppData", "LocalLow", "RussianFishingLLC", "RussianFishing4CN", "Player.log")
	if err := os.MkdirAll(filepath.Dir(logPath), 0o755); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(logPath, []byte("line1\n\nline2\nSteamAPI_Init failed\n"), 0o644); err != nil {
		t.Fatal(err)
	}
	gotPath, gotTail := readRecentUnityPlayerLog(profile, time.Now(), 2)
	if gotPath != logPath || gotTail != "line2\nSteamAPI_Init failed" {
		t.Fatalf("readRecentUnityPlayerLog 不符: path=%q tail=%q", gotPath, gotTail)
	}

	hint := formatGameExitHint(`E:\SteamLibrary\steamapps\common\RussianFishing4\rf4_x64.exe`, 0, false, gotPath, gotTail)
	if !strings.Contains(hint, "Steam 客户端") || !strings.Contains(hint, "SteamAPI_Init failed") {
		t.Fatalf("exit hint 缺少关键信息:\n%s", hint)
	}
}

func TestStartSessionOfflineAndRevokedCache(t *testing.T) {
	t.Setenv("LOCALAPPDATA", t.TempDir())
	certPEM := []byte("test-certificate")
	sum := sha256.Sum256(certPEM)
	cfg := config{
		Host:    "127.0.0.1",
		Port:    443,
		Server:  "127.0.0.1:443",
		Account: "angler",
		certPEM: certPEM,
	}
	session := launcherSession{
		Version:    1,
		Server:     canonicalServer(cfg.Host, cfg.Port),
		Login:      "angler",
		Userid:     1001001,
		Token:      "tok-1",
		Logintoken: "ltok-1",
		ExpiresAt:  time.Now().Add(time.Hour).Unix(),
		CertSHA256: hex.EncodeToString(sum[:]),
	}
	if err := saveLoginSession(loginCachePath(), session); err != nil {
		t.Fatalf("saveLoginSession failed: %v", err)
	}

	if err := evaluateStartSession(session, cfg, "angler", time.Now(), func(config, launcherSession) error {
		return errors.New("dial timeout")
	}); !errors.Is(err, errGatewayUnavailable) {
		t.Fatalf("离线必须拦截缓存启动: %v", err)
	}
	if _, err := os.Stat(loginCachePath()); err != nil {
		t.Fatalf("临时离线应保留缓存: %v", err)
	}
	lan := cfg
	lan.Host, lan.Port = "26.1.2.3", 8443
	remote := session
	remote.Server = canonicalServer(lan.Host, lan.Port)
	if err := evaluateStartSession(remote, lan, "angler", time.Now(), func(c config, _ launcherSession) error {
		if c.Host != lan.Host || c.Port != lan.Port {
			t.Fatal("未校验房主的实际地址和端口")
		}
		return nil
	}); err != nil {
		t.Fatalf("房主在线时应允许加入: %v", err)
	}
	if err := evaluateStartSession(session, cfg, "angler", time.Now(), func(config, launcherSession) error {
		return errSessionRevoked
	}); !errors.Is(err, errSessionRevoked) {
		t.Fatalf("启动校验命中已吊销会话应返回 errSessionRevoked: %v", err)
	}
	if _, err := os.Stat(loginCachePath()); !os.IsNotExist(err) {
		t.Fatalf("启动校验发现会话失效后应删除登录缓存: err=%v", err)
	}
}

func TestCanceledHubLaunchStopsBeforeValidation(t *testing.T) {
	res := executeGameLaunch(launchRequest{
		IsClosed: func() bool { return true },
	})
	if res.FailureCode != "canceled" || res.Launched {
		t.Fatalf("未取消启动请求: %+v", res)
	}
}

func TestLaunchConfigPreservesSavedServer(t *testing.T) {
	dir := t.TempDir()
	game := filepath.Join(dir, "rf4_x64.exe")
	if err := os.WriteFile(game, []byte("stub"), 0600); err != nil {
		t.Fatal(err)
	}
	base := config{Server: "127.0.0.1:443", Account: "angler", GamePath: dir}
	cfg, status, err := launchConfig(base, "26.1.2.3:8443")
	if err != nil || status != "" || cfg.Server != base.Server || cfg.Host != "26.1.2.3" || cfg.Port != 8443 || cfg.GamePath != game || cfg.Account != base.Account {
		t.Fatalf("launch config %+v %s %v", cfg, status, err)
	}
	path := filepath.Join(dir, "join.json")
	if err := saveConfigAt(path, cfg, dir); err != nil {
		t.Fatal(err)
	}
	saved, _ := loadConfigAt(path, dir)
	if saved.Server != base.Server || saved.Account != base.Account || saved.GamePath != game {
		t.Fatal("locked launch must retain the saved server and persist the account and executable")
	}
	raw, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	var fields map[string]json.RawMessage
	if err := json.Unmarshal(raw, &fields); err != nil {
		t.Fatal(err)
	}
	for key := range fields {
		switch strings.ToLower(key) {
		case "host", "port", "password", "ticket", "token", "logintoken":
			t.Errorf("unexpected runtime field in join.json: %s", key)
		}
	}
	cfg.Account, cfg.GamePath = "", ""
	if err := saveConfigAt(path, cfg, dir); err != nil {
		t.Fatal(err)
	}
	if cleared, _ := loadConfigAt(path, dir); cleared.Account != "" || cleared.GamePath != "" || cleared.Server != base.Server {
		t.Fatal("clearing account and game must not change the saved server")
	}
	for _, tc := range []struct{ server, want string }{{"26.1.2.3:70000", "gateway"}, {"26.1.2.3:443", "game"}} {
		if _, code, err := launchConfig(config{}, tc.server); err == nil || code != tc.want {
			t.Errorf("%q: %s %v", tc.server, code, err)
		}
	}
}
