//go:build windows

package main

import (
	"crypto/tls"
	"net"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func TestVirtualLANIPClassificationAndPort26(t *testing.T) {
	cases := []struct {
		ip        string
		wantLAN   bool
		wantLabel string
	}{
		{"127.0.0.1", true, "本机回环"},
		{"192.168.1.100", true, "局域网内网"},
		{"10.0.0.5", true, "局域网内网"},
		{"172.16.0.8", true, "局域网内网"},
		{"26.12.34.56", true, "Radmin"},
		{"25.12.34.56", true, "Hamachi"},
		{"100.64.12.34", true, "Tailscale"},
		{"198.18.0.10", true, "TUN"},
		{"8.8.8.8", false, ""},
	}
	for _, tc := range cases {
		ip := net.ParseIP(tc.ip)
		gotLAN, label := classifyLANNetwork(ip)
		if gotLAN != tc.wantLAN {
			t.Fatalf("classifyLANNetwork(%s) = (%v, %q), want %v", tc.ip, gotLAN, label, tc.wantLAN)
		}
		if tc.wantLabel != "" && !strings.Contains(label, tc.wantLabel) {
			t.Fatalf("classifyLANNetwork(%s) label = %q, expected %q", tc.ip, label, tc.wantLabel)
		}
		if isAllowedLocalOrLANIP(ip) != tc.wantLAN {
			t.Fatalf("isAllowedLocalOrLANIP(%s) mismatch", tc.ip)
		}
	}

	// 26 段 + 26 端口走本机 443 本地反代映射。
	plan := connectionPlanForIP(net.ParseIP("26.12.34.56"), 26, nil)
	if !plan.UseProxy || plan.HostsIP != "127.0.0.1" || plan.ProxyHost != "26.12.34.56" {
		t.Fatalf("unexpected plan for 26.12.34.56:26: %+v", plan)
	}
	if got := proxyUpstreamTLSMinVersion("26.12.34.56"); got != tls.VersionTLS12 {
		t.Fatalf("proxyUpstreamTLSMinVersion(26.12.34.56) = 0x%x, want TLS 1.2 (0x%x)", got, tls.VersionTLS12)
	}
	if got := proxyUpstreamTLSMinVersion("8.8.8.8"); got != tls.VersionTLS13 {
		t.Fatalf("proxyUpstreamTLSMinVersion(8.8.8.8) = 0x%x, want TLS 1.3 (0x%x)", got, tls.VersionTLS13)
	}
}

func TestNormalizeServerInputFoolproof(t *testing.T) {
	host, port, canonical, err := normalizeServerInput("https://26.1.2.3:26/login", 443)
	if err != nil || host != "26.1.2.3" || port != 26 || canonical != "26.1.2.3:26" {
		t.Fatalf("https + port 26 normalize failed: host=%q port=%d canonical=%q err=%v", host, port, canonical, err)
	}

	host, port, canonical, err = normalizeServerInput("26。1。2。3：26", 443)
	if err != nil || host != "26.1.2.3" || port != 26 || canonical != "26.1.2.3:26" {
		t.Fatalf("fullwidth punctuation normalize failed: host=%q port=%d canonical=%q err=%v", host, port, canonical, err)
	}
}

func TestNormalizeGamePathAutoFindsParentOrChild(t *testing.T) {
	root := t.TempDir()
	gameDir := filepath.Join(root, "RussianFishing4")
	subDir := filepath.Join(gameDir, "Game")
	exe := filepath.Join(gameDir, "rf4_x64.exe")
	if err := os.MkdirAll(subDir, 0o755); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(exe, []byte("exe"), 0o644); err != nil {
		t.Fatal(err)
	}

	// 选中父目录（common）或子目录（Game）都能自动定位到 rf4_x64.exe。
	if got, err := normalizeGamePath(root); err != nil || got != exe {
		t.Fatalf("parent dir fallback = (%q, %v), want %q", got, err, exe)
	}
	if got, err := normalizeGamePath(subDir); err != nil || got != exe {
		t.Fatalf("child dir fallback = (%q, %v), want %q", got, err, exe)
	}
}
