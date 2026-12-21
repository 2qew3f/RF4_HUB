//go:build windows

package main

import (
	"crypto/ed25519"
	"fmt"
	"net"
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"strings"
	"testing"
	"time"

	"github.com/OpenFisherCommunity/RF4_HUB/compatibility/internal/joinconfig"
	"golang.org/x/sys/windows"
)

func TestLANPortIsIndependentOfPreviousHost(t *testing.T) {
	setPackagedConfigForTest(t, "127.0.0.1", 443, "CN")
	game := filepath.Join(t.TempDir(), "rf4_x64.exe")
	if err := os.WriteFile(game, []byte("stub"), 0600); err != nil {
		t.Fatal(err)
	}
	prev := config{Host: "10.8.0.1", Port: 8443, Server: "10.8.0.1:8443", GamePath: game}
	for _, tc := range []struct{ input, want string }{
		{"\u200b２６．１．２．３\ufeff", "26.1.2.3:443"},
		{"25.20.30.40/8", "25.20.30.40:443"},
		{"100.100.15.5/32", "100.100.15.5:443"},
		{"198.19.1.2：２６", "198.19.1.2:26"},
		{"10.10.1.2:8443", "10.10.1.2:8443"},
		{"[fd7a:1234::2]:9443", "[fd7a:1234::2]:9443"},
		{"fd00::22/64", "[fd00::22]:443"},
	} {
		cfg, _, err := launchConfig(prev, tc.input)
		got := canonicalServer(cfg.Host, cfg.Port)
		if err != nil || got != tc.want || cfg.Server != prev.Server || detectConnMode(tc.input) != connModeLAN {
			t.Errorf("%q got=%q err=%v", tc.input, got, err)
		}
	}
	packagedPort = "7443"
	for raw, want := range map[string]int{"26.1.2.3": 7443, "26.1.2.3:443": 443} {
		if cfg, _, err := launchConfig(prev, raw); err != nil || cfg.Port != want {
			t.Errorf("%q port=%d err=%v", raw, cfg.Port, err)
		}
	}
}

func TestLANAddressSurvivesSignedGatewayConfig(t *testing.T) {
	clearRuntimeEnv(t)
	setPackagedConfigForTest(t, "127.0.0.1", 443, "CN")
	server, key, _, _ := newSignedJoinServer(t, "127.0.0.1", 443, "CN")
	resolver := runtimeResolver{exeDir: t.TempDir(), cacheDir: t.TempDir(), client: server.Client()}
	cli := runtimeOverrides{ConfigKey: joinconfig.EncodePublicKey(key.Public().(ed25519.PublicKey)), ConfigURL: server.URL + joinconfig.EndpointPath}
	cfg := packagedDefaults()
	cfg.Server = "26.1.2.3:8443"
	res, err := resolver.resolve(cfg, cli, false)
	if err != nil || res.Sources.Cert != sourceRemote || res.Config.Host != "26.1.2.3" || res.Config.Port != 8443 {
		t.Fatalf("lost virtual gateway: %s:%d, %v", res.Config.Host, res.Config.Port, err)
	}
	conn, err := net.DialTimeout("tcp", server.Listener.Addr().String(), time.Second)
	if err != nil {
		t.Fatal(err)
	}
	defer conn.Close()
	if err := checkGatewayTLS(conn, res.Config); err != nil {
		t.Fatal(err)
	}
}

func TestLANGatewayRejectsWrongCertAndPlainHTTP(t *testing.T) {
	for _, plain := range []bool{false, true} {
		var server *httptest.Server
		if plain {
			server = httptest.NewServer(http.NotFoundHandler())
		} else {
			server = httptest.NewTLSServer(http.NotFoundHandler())
		}
		conn, err := net.DialTimeout("tcp", server.Listener.Addr().String(), time.Second)
		if err != nil {
			server.Close()
			t.Fatal(err)
		}
		err = checkGatewayTLS(conn, config{Host: "100.80.1.2", certPEM: newDistinctTestCert(t)})
		conn.Close()
		server.Close()
		if err == nil || gatewayErrorHint(err) == "" {
			t.Errorf("plain=%v, unexpected result %v", plain, err)
		}
	}
}

func TestLANDiagnoseInvalidTargetNeverFallsBack(t *testing.T) {
	clearRuntimeEnv(t)
	t.Setenv("RF4_HUB_LOCAL_ONLY", "1")
	s := collectDiagnose(diagOptions{Args: []string{"--server", "26.2.3.4:70000"}})
	if s.ServerAddr != "" || s.Fails == 0 || !strings.Contains(s.Report, "地址无效，跳过连通性、Hosts 和证书检查") || strings.Contains(s.Report, "生效地址:") {
		t.Fatal(s.Report)
	}
}

func TestDiagnoseDistinguishesLocalAndLANMode(t *testing.T) {
	clearRuntimeEnv(t)
	t.Setenv("RF4_HUB_LOCAL_ONLY", "1")
	for _, tc := range []struct{ addr, detail string }{
		{"192.168.250.250:8443", "局域网反代模式"},
		{"192.168.250.250:443", "无需检测本机 443 端口"},
		{"127.0.0.1:443", "地址是本机回环"},
	} {
		s := collectDiagnose(diagOptions{Args: []string{"--server", tc.addr}})
		if s.ServerAddr != tc.addr || !strings.Contains(s.Report, tc.detail) {
			t.Errorf("%s: %s", tc.addr, s.Report)
		}
	}
}

func TestLANFailureHintsAndHostListeners(t *testing.T) {
	seen := map[string]bool{}
	for _, err := range []error{windows.WSAECONNREFUSED, windows.WSAEHOSTUNREACH, os.ErrDeadlineExceeded, &net.DNSError{Err: "lookup"}} {
		hint := gatewayErrorHint(fmt.Errorf("login: %w", err))
		if hint == "" || seen[hint] {
			t.Fatalf("missing or ambiguous hint: %v", err)
		}
		seen[hint] = true
	}
	var report strings.Builder
	hostLANNotes(serverConfigSummary{Loaded: true, LoginAddr: "127.0.0.1:8443", RealtimeAddr: ":9341"}, func(level, format string, args ...any) {
		report.WriteString(level + " " + fmt.Sprintf(format, args...) + "\n")
	})
	if !strings.Contains(report.String(), "warn 房主登录端口 8443") || !strings.Contains(report.String(), "实时端口配置为 9341") {
		t.Fatal(report.String())
	}
}
