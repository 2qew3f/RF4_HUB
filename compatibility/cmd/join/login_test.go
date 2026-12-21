//go:build windows

package main

import (
	"bytes"
	"crypto/ed25519"
	"crypto/rand"
	"crypto/sha256"
	"crypto/x509"
	"encoding/hex"
	"encoding/json"
	"encoding/pem"
	"errors"
	"math/big"
	"net"
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"strconv"
	"strings"
	"testing"
	"time"

	"github.com/OpenFisherCommunity/RF4_HUB/compatibility/internal/joinconfig"
)

func TestNormalizeServerInput(t *testing.T) {
	cases := []struct {
		raw         string
		defaultPort int
		wantHost    string
		wantPort    int
		wantCanon   string
	}{
		{raw: "127.0.0.1", defaultPort: 443, wantHost: "127.0.0.1", wantPort: 443, wantCanon: "127.0.0.1:443"},
		{raw: "localhost:8443", defaultPort: 443, wantHost: "localhost", wantPort: 8443, wantCanon: "localhost:8443"},
		{raw: "EXAMPLE.com", defaultPort: 8443, wantHost: "example.com", wantPort: 8443, wantCanon: "example.com:8443"},
		{raw: "[::1]:443", defaultPort: 443, wantHost: "::1", wantPort: 443, wantCanon: "[::1]:443"},
		{raw: "::1", defaultPort: 443, wantHost: "::1", wantPort: 443, wantCanon: "[::1]:443"},
	}
	for _, tc := range cases {
		t.Run(tc.raw, func(t *testing.T) {
			host, port, canonical, err := normalizeServerInput(tc.raw, tc.defaultPort)
			if err != nil || host != tc.wantHost || port != tc.wantPort || canonical != tc.wantCanon {
				t.Fatalf("规范化结果: host=%q port=%d canonical=%q err=%v", host, port, canonical, err)
			}
		})
	}
	for _, raw := range []string{"", "bad host", "127.0.0.1:99999", "127.0.0.1:abc"} {
		if _, _, _, err := normalizeServerInput(raw, 443); err == nil {
			t.Fatalf("非法地址 %q 应被拒绝", raw)
		}
	}
}

func testServerCertPEM(server *httptest.Server) []byte {
	return pem.EncodeToMemory(&pem.Block{Type: "CERTIFICATE", Bytes: server.TLS.Certificates[0].Certificate[0]})
}

func testServerPort(t *testing.T, server *httptest.Server) int {
	t.Helper()
	return testRequestPort(t, server.Listener.Addr().String())
}

func testRequestPort(t *testing.T, address string) int {
	t.Helper()
	_, portText, err := net.SplitHostPort(address)
	if err != nil {
		t.Fatal(err)
	}
	port, err := strconv.Atoi(portText)
	if err != nil {
		t.Fatal(err)
	}
	return port
}

func TestRequestJoinLogin(t *testing.T) {
	certPEM := []byte(nil)
	server := httptest.NewTLSServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		if r.Method != http.MethodPost || r.URL.Path != joinLoginPath {
			t.Errorf("请求方法或路径不符: %s %s", r.Method, r.URL.Path)
		}
		if err := r.ParseForm(); err != nil {
			t.Error(err)
		}
		if r.PostForm.Get("login") != "angler" || r.PostForm.Get("password") != passwordSHA1("secret") {
			t.Errorf("凭据协议不符: %v", r.PostForm)
		}
		now := time.Now()
		cfg, err := joinconfig.NewConfig("127.0.0.1", testRequestPort(t, r.Host), "CN", "RF4_TEST", certPEM, now)
		if err != nil {
			t.Error(err)
			http.Error(w, "config", http.StatusInternalServerError)
			return
		}
		w.Header().Set("Content-Type", "application/json")
		_ = json.NewEncoder(w).Encode(joinLoginResponse{
			Config:     cfg,
			Userid:     1001001,
			Token:      "local|token|1001001|test",
			Logintoken: "local|login|1001001|test",
			ExpiresAt:  now.Add(time.Hour).Unix(),
		})
	}))
	defer server.Close()
	certPEM = testServerCertPEM(server)
	cfg := config{Host: "127.0.0.1", Port: testServerPort(t, server), certPEM: certPEM}
	got, err := requestLoginProof(cfg, "angler", "secret", "")
	if err != nil {
		t.Fatal(err)
	}
	if got.Userid != 1001001 || got.Token == "" || got.Logintoken == "" || got.CertSHA256 == "" {
		t.Fatalf("登录响应不完整: %+v", got)
	}
}

func TestRoomTicketOverTLS(t *testing.T) {
	certPEM := []byte(nil)
	server := httptest.NewTLSServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		if r.Method != http.MethodPost || r.URL.Path != joinLoginPath {
			t.Errorf("请求方法或路径不符: %s %s", r.Method, r.URL.Path)
		}
		if err := r.ParseForm(); err != nil {
			t.Error(err)
		}
		if r.PostForm.Get("login") != "angler" || r.PostForm.Has("password") || r.PostForm.Get("room_ticket") != strings.Repeat("a", 64) {
			t.Error("expected one ticket and no password")
		}
		now := time.Now()
		cfg, err := joinconfig.NewConfig("127.0.0.1", testRequestPort(t, r.Host), "CN", "RF4_TEST", certPEM, now)
		if err != nil {
			t.Error(err)
			http.Error(w, "config", http.StatusInternalServerError)
			return
		}
		w.Header().Set("Content-Type", "application/json")
		_ = json.NewEncoder(w).Encode(joinLoginResponse{
			Config:     cfg,
			Userid:     1001001,
			Token:      "local|token|1001001|test",
			Logintoken: "local|login|1001001|test",
			ExpiresAt:  now.Add(time.Hour).Unix(),
		})
	}))
	defer server.Close()
	certPEM = testServerCertPEM(server)
	cfg := config{Host: "127.0.0.1", Port: testServerPort(t, server), certPEM: certPEM}
	got, err := requestLoginProof(cfg, "angler", "", strings.Repeat("a", 64))
	if err != nil {
		t.Fatal(err)
	}
	if got.Userid != 1001001 || got.Token == "" || got.Logintoken == "" || got.CertSHA256 == "" {
		t.Fatalf("登录响应不完整: %+v", got)
	}
}

func newDistinctTestCert(t *testing.T) []byte {
	t.Helper()
	publicKey, privateKey, err := ed25519.GenerateKey(rand.Reader)
	if err != nil {
		t.Fatal(err)
	}
	tmpl := &x509.Certificate{
		SerialNumber: big.NewInt(2),
		NotBefore:    time.Now().Add(-time.Hour),
		NotAfter:     time.Now().Add(time.Hour),
		DNSNames:     []string{"other.example.test"},
		KeyUsage:     x509.KeyUsageDigitalSignature,
		ExtKeyUsage:  []x509.ExtKeyUsage{x509.ExtKeyUsageServerAuth},
	}
	der, err := x509.CreateCertificate(rand.Reader, tmpl, tmpl, publicKey, privateKey)
	if err != nil {
		t.Fatal(err)
	}
	return pem.EncodeToMemory(&pem.Block{Type: "CERTIFICATE", Bytes: der})
}

func TestRequestJoinLoginRejectsCertificateMismatch(t *testing.T) {
	otherCert := newDistinctTestCert(t)
	server := httptest.NewTLSServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		cfg, err := joinconfig.NewConfig("127.0.0.1", testRequestPort(t, r.Host), "CN", "RF4_TEST", otherCert, time.Now())
		if err != nil {
			t.Error(err)
			http.Error(w, "config", http.StatusInternalServerError)
			return
		}
		_ = json.NewEncoder(w).Encode(joinLoginResponse{
			Config:     cfg,
			Userid:     1001001,
			Token:      "local|token|1001001|test",
			Logintoken: "local|login|1001001|test",
			ExpiresAt:  time.Now().Add(time.Hour).Unix(),
		})
	}))
	defer server.Close()
	cfg := config{Host: "127.0.0.1", Port: testServerPort(t, server), certPEM: testServerCertPEM(server)}
	if _, err := requestLoginProof(cfg, "angler", "secret", ""); err == nil || !strings.Contains(err.Error(), "TLS 对端证书不一致") {
		t.Fatalf("证书不一致应被拒绝: %v", err)
	}
}

func TestLoginSessionDPAPIAndBinding(t *testing.T) {
	certPEM := []byte("test-certificate")
	sum := sha256.Sum256(certPEM)
	session := launcherSession{
		Version:    1,
		Server:     "127.0.0.1:443",
		Login:      "angler",
		Userid:     1001001,
		Token:      "session-token-secret",
		Logintoken: "login-token-secret",
		ExpiresAt:  time.Now().Add(time.Hour).Unix(),
		CertSHA256: hex.EncodeToString(sum[:]),
	}
	path := filepath.Join(t.TempDir(), "login.bin")
	if err := saveLoginSession(path, session); err != nil {
		t.Fatal(err)
	}
	stored, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	if bytes.Contains(stored, []byte("session-token-secret")) || bytes.Contains(stored, []byte("login-token-secret")) {
		t.Fatal("DPAPI 缓存中不应出现明文令牌")
	}
	loaded, err := loadLoginSession(path)
	if err != nil {
		t.Fatal(err)
	}
	cfg := config{Host: "127.0.0.1", Port: 443, certPEM: certPEM}
	if err := sessionMatches(loaded, cfg, "angler", time.Now()); err != nil {
		t.Fatalf("有效缓存应匹配: %v", err)
	}
	changed := loaded
	changed.Server = "192.0.2.10:443"
	if err := sessionMatches(changed, cfg, "angler", time.Now()); err == nil {
		t.Fatal("其他服务器缓存不应匹配")
	}
	changed = loaded
	changed.Login = "other"
	if err := sessionMatches(changed, cfg, "angler", time.Now()); err == nil {
		t.Fatal("其他账号缓存不应匹配")
	}
	changed = loaded
	changed.ExpiresAt = time.Now().Add(-time.Second).Unix()
	if err := sessionMatches(changed, cfg, "angler", time.Now()); err == nil || !strings.Contains(err.Error(), "过期") {
		t.Fatalf("过期缓存应被拒绝: %v", err)
	}
	changed = loaded
	changed.CertSHA256 = strings.Repeat("0", 64)
	if err := sessionMatches(changed, cfg, "angler", time.Now()); err == nil {
		t.Fatal("证书变化后缓存不应匹配")
	}
}

func TestWriteGameSessionPreservesUnknownFields(t *testing.T) {
	appData := t.TempDir()
	t.Setenv("APPDATA", appData)
	path := gameSessionPath("CN", appData)
	if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
		t.Fatal(err)
	}
	original := `{"version":"4.0.25034","login":"old","login_token":"old-token","token_timestamp":1,"unknown":{"keep":true}}`
	if err := os.WriteFile(path, []byte(original), 0o600); err != nil {
		t.Fatal(err)
	}
	expires := time.Now().Add(time.Hour).Unix()
	session := launcherSession{Login: "angler", Logintoken: "local|login|1001001|test", ExpiresAt: expires}
	if err := writeGameSession("CN", session, time.Now()); err != nil {
		t.Fatal(err)
	}
	data, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	var got map[string]json.RawMessage
	if err := json.Unmarshal(data, &got); err != nil {
		t.Fatal(err)
	}
	var version string
	if err := json.Unmarshal(got["version"], &version); err != nil || version != "4.0.25034" {
		t.Fatalf("版本未保留: %s", data)
	}
	var unknown map[string]bool
	if err := json.Unmarshal(got["unknown"], &unknown); err != nil || !unknown["keep"] {
		t.Fatalf("未知字段未保留: %s", data)
	}
	if string(got["login"]) != `"angler"` || string(got["login_token"]) != `"local|login|1001001|test"` || string(got["token_timestamp"]) != strconv.FormatInt(expires, 10) {
		t.Fatalf("会话令牌未正确写入: %s", data)
	}
	if err := writeGameSession("CN", launcherSession{Login: "angler", Logintoken: "expired", ExpiresAt: time.Now().Add(-time.Second).Unix()}, time.Now()); err == nil {
		t.Fatal("过期令牌不应写入游戏会话")
	}
}

func TestWriteGameSessionPreservesUTF8BOM(t *testing.T) {
	appData := t.TempDir()
	t.Setenv("APPDATA", appData)
	path := gameSessionPath("CN", appData)
	if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
		t.Fatal(err)
	}
	bom := []byte("\xef\xbb\xbf")
	original := append(append([]byte(nil), bom...), []byte(`{"version":"4.0.25034","login":"old","unknown":{"keep":true}}`)...)
	if err := os.WriteFile(path, original, 0o600); err != nil {
		t.Fatal(err)
	}
	expires := time.Now().Add(time.Hour).Unix()
	session := launcherSession{Login: "angler", Logintoken: "local|login|1001001|test", ExpiresAt: expires}
	if err := writeGameSession("CN", session, time.Now()); err != nil {
		t.Fatal(err)
	}
	data, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	if !bytes.HasPrefix(data, bom) {
		t.Fatalf("写回后丢失 UTF-8 BOM: %x", data)
	}
	var got map[string]json.RawMessage
	if err := json.Unmarshal(bytes.TrimPrefix(data, bom), &got); err != nil {
		t.Fatal(err)
	}
	var version string
	if err := json.Unmarshal(got["version"], &version); err != nil || version != "4.0.25034" {
		t.Fatalf("版本未保留: %s", data)
	}
	var unknown map[string]bool
	if err := json.Unmarshal(got["unknown"], &unknown); err != nil || !unknown["keep"] {
		t.Fatalf("未知字段未保留: %s", data)
	}
	if string(got["login"]) != `"angler"` || string(got["login_token"]) != `"local|login|1001001|test"` || string(got["token_timestamp"]) != strconv.FormatInt(expires, 10) {
		t.Fatalf("会话令牌未正确写入: %s", data)
	}
}

func TestRequestJoinLoginReportsCredentialsError(t *testing.T) {
	server := httptest.NewTLSServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		w.WriteHeader(http.StatusUnauthorized)
		_, _ = w.Write([]byte(`{"error":"invalid credentials"}`))
	}))
	defer server.Close()
	cfg := config{Host: "127.0.0.1", Port: testServerPort(t, server), certPEM: testServerCertPEM(server)}
	if _, err := requestLoginProof(cfg, "angler", "wrong", ""); err == nil || !strings.Contains(err.Error(), "账号或密码错误") {
		t.Fatalf("错误密码提示不明确: %v", err)
	}
}

func TestHubRejectedLoginDoesNotUseCachedSession(t *testing.T) {
	clearRuntimeEnv(t)
	t.Setenv("LOCALAPPDATA", t.TempDir())
	t.Setenv("RF4_HUB_MANAGED", "1")
	t.Setenv("RF4_HUB_SURFACE", "lan")
	game := filepath.Join(t.TempDir(), "rf4_x64.exe")
	if err := os.WriteFile(game, []byte("stub"), 0600); err != nil {
		t.Fatal(err)
	}

	// Exercise the worker after request validation, using a loopback TLS fixture.
	mux := http.NewServeMux()
	server := httptest.NewTLSServer(mux)
	defer server.Close()
	pub, priv, err := ed25519.GenerateKey(rand.Reader)
	if err != nil {
		t.Fatal(err)
	}
	cert := testServerCertPEM(server)
	cfg, err := joinconfig.NewConfig("127.0.0.1", testServerPort(t, server), "CN", "RF4_TEST", cert, time.Now())
	if err != nil {
		t.Fatal(err)
	}
	envelope, err := joinconfig.Seal(cfg, priv)
	if err != nil {
		t.Fatal(err)
	}
	mux.HandleFunc(joinconfig.EndpointPath, func(w http.ResponseWriter, _ *http.Request) {
		_, _ = w.Write(envelope)
	})
	mux.HandleFunc(joinLoginPath, func(w http.ResponseWriter, _ *http.Request) {
		http.Error(w, "denied", http.StatusUnauthorized)
	})
	cli := runtimeOverrides{Server: server.Listener.Addr().String(), ConfigKey: joinconfig.EncodePublicKey(pub)}
	sum := sha256.Sum256(cert)
	cached := launcherSession{Version: 1, Server: cli.Server, Login: "angler", Userid: 1,
		Token: "session", Logintoken: "login", ExpiresAt: time.Now().Add(time.Hour).Unix(), CertSHA256: hex.EncodeToString(sum[:])}
	for _, tc := range []struct{ password, ticket, want string }{
		{"wrong", "", "denied"},
		{"", strings.Repeat("a", 64), "invitation"},
	} {
		if err := saveLoginSession(loginCachePath(), cached); err != nil {
			t.Fatal(err)
		}
		req := hubRequest{favoriteLogin: favoriteLogin{Server: cli.Server, Key: cli.ConfigKey, Account: cached.Login, Password: tc.password},
			Game: game, Ticket: tc.ticket}
		// Stop before connection setup even if a rejected login accidentally succeeds.
		var steps []string
		got := runHubSession(req, cli, func() bool { return len(steps) >= 2 }, func(step string) { steps = append(steps, step) })
		if got != tc.want || strings.Join(steps, ",") != "identity,auth" {
			t.Fatalf("status %q, want %q, steps %v", got, tc.want, steps)
		}
	}
}

func TestJoinBanNoticeIsNotAPasswordError(t *testing.T) {
	t.Setenv("LOCALAPPDATA", t.TempDir())
	const notice = "账户已封禁\n解封时间：2099-01-01 08:00:00 UTC+8\n封禁理由：聊天违规"
	server := httptest.NewTLSServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		w.WriteHeader(http.StatusForbidden)
		_ = json.NewEncoder(w).Encode(map[string]string{"code": "account_banned", "error": notice})
	}))
	defer server.Close()
	cfg := config{Host: "127.0.0.1", Port: testServerPort(t, server), certPEM: testServerCertPEM(server)}
	_, _, _, err := loginWithTicket(cfg, "angler", "test", "")
	var banned *accountBanError
	if !errors.As(err, &banned) || banned.notice != notice || errors.Is(err, errInvalidCredentials) {
		t.Fatalf("封禁说明未正确识别: %v", err)
	}
}

func TestStartRequiresLiveGateway(t *testing.T) {
	t.Setenv("LOCALAPPDATA", t.TempDir())
	server := httptest.NewTLSServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		if r.URL.Path != joinSessionPath {
			t.Errorf("unexpected route %s", r.URL.Path)
		}
		if r.FormValue("login") == "wrong-service" {
			_, _ = w.Write([]byte(`{"status":"healthy"}`))
			return
		}
		_, _ = w.Write([]byte(`{"ok":true}`))
	}))
	defer server.Close()
	cfg := config{Host: "127.0.0.1", Port: testServerPort(t, server), certPEM: testServerCertPEM(server)}
	sum := sha256.Sum256(cfg.certPEM)
	session := launcherSession{Version: 1, Server: canonicalServer(cfg.Host, cfg.Port),
		Login: "angler", Userid: 1, Token: "test", Logintoken: "test",
		ExpiresAt: time.Now().Add(time.Hour).Unix(), CertSHA256: hex.EncodeToString(sum[:])}
	check := func() error {
		return evaluateStartSession(session, cfg, session.Login, time.Now(), verifyJoinSession)
	}
	if err := check(); err != nil {
		t.Fatal(err)
	}
	session.Login = "wrong-service"
	if err := check(); !errors.Is(err, errGatewayUnavailable) {
		t.Fatalf("unrelated HTTPS service: %v", err)
	}
	session.Login = "angler"
	server.Close()
	if err := check(); !errors.Is(err, errGatewayUnavailable) {
		t.Fatalf("closed port: %v", err)
	}
}

func TestLaunchLocaleSync(t *testing.T) {
	clearRuntimeEnv(t)
	for _, tc := range []struct{ name, selected, forced, reply, want string }{
		{"new choice", "ru", "", "RU", "RU"},
		{"different PC", "", "", "FR", "FR"},
		{"old gateway", "en", "", "", ""},
		{"Portuguese preference", "pt", "", "EN", "EN"},
		{"region override", "ru", "US", "US", "US"},
	} {
		t.Run(tc.name, func(t *testing.T) {
			srv := httptest.NewTLSServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
				wantTag := tc.selected
				if tc.forced != "" {
					wantTag = ""
				}
				if r.PostFormValue("game_locale") != wantTag || r.PostFormValue("game_region") != tc.forced {
					t.Error("unexpected language preference submission")
				}
				body := map[string]any{"ok": true}
				if tc.reply != "" {
					body["game_region"] = tc.reply
				}
				_ = json.NewEncoder(w).Encode(body)
			}))
			defer srv.Close()
			cfg := config{Host: "127.0.0.1", Port: testServerPort(t, srv), certPEM: testServerCertPEM(srv), Language: "zh", Region: "CN"}
			p := launchLocale{language: tc.selected, region: tc.forced}
			if err := p.verify(cfg, launcherSession{Login: "angler", Token: "test", Logintoken: "test"}); err != nil {
				t.Fatal(err)
			}
			if p.resolved != tc.want {
				t.Fatalf("resolved %q, want %q", p.resolved, tc.want)
			}
		})
	}
}

func TestLaunchLocaleFallsBackFromPortugueseOnOldGateway(t *testing.T) {
	clearRuntimeEnv(t)
	attempts := 0
	srv := httptest.NewTLSServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		attempts++
		if attempts == 1 {
			if r.PostFormValue("game_locale") != "pt" {
				t.Fatalf("first attempt game_locale=%q", r.PostFormValue("game_locale"))
			}
			w.WriteHeader(http.StatusBadRequest)
			_, _ = w.Write([]byte(`{"error":"unsupported game locale"}`))
			return
		}
		if r.PostFormValue("game_locale") != "" || r.PostFormValue("game_region") != "EN" {
			t.Fatalf("fallback form locale=%q region=%q", r.PostFormValue("game_locale"), r.PostFormValue("game_region"))
		}
		_ = json.NewEncoder(w).Encode(map[string]any{"ok": true, "game_region": "EN"})
	}))
	defer srv.Close()
	cfg := config{Host: "127.0.0.1", Port: testServerPort(t, srv), certPEM: testServerCertPEM(srv)}
	p := launchLocale{language: "pt"}
	if err := p.verify(cfg, launcherSession{Login: "angler", Token: "test", Logintoken: "test"}); err != nil {
		t.Fatal(err)
	}
	if attempts != 2 || p.resolved != "EN" {
		t.Fatalf("attempts=%d resolved=%q", attempts, p.resolved)
	}
}

func TestHubSessionLaunchLocale(t *testing.T) {
	clearRuntimeEnv(t)
	if p := sessionLaunchLocale(runtimeOverrides{Language: "pt"}); p.language != "pt" || p.region != "" {
		t.Fatalf("hub --lang pt = %+v", p)
	}
	if p := sessionLaunchLocale(runtimeOverrides{Language: "pt-BR"}); p.language != "pt" || p.region != "" {
		t.Fatalf("hub --lang pt-BR = %+v", p)
	}
	if p := sessionLaunchLocale(runtimeOverrides{Language: "en", Region: "CN"}); p.region != "CN" || p.language != "" {
		t.Fatalf("explicit region must win: %+v", p)
	}
	if p := sessionLaunchLocale(runtimeOverrides{}); p.language != "" || p.region != "" {
		t.Fatalf("empty hub session must not invent a locale: %+v", p)
	}
}
