//go:build windows

package main

import (
	"os"
	"path/filepath"
	"testing"
)

func writeFakeServer(t *testing.T, dir string, include []string) {
	t.Helper()
	for _, name := range include {
		if err := os.WriteFile(filepath.Join(dir, name), []byte("stub"), 0o644); err != nil {
			t.Fatal(err)
		}
	}
}

func writeFakeStaticDB(t *testing.T, baseDir string) string {
	t.Helper()
	staticPath := filepath.Join(baseDir, "server_data", "static.sqlite3")
	if err := os.MkdirAll(filepath.Dir(staticPath), 0o755); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(staticPath, []byte("sqlite-stub"), 0o644); err != nil {
		t.Fatal(err)
	}
	return staticPath
}

func TestResolveServerBinDirFindsBinSubdir(t *testing.T) {
	root := t.TempDir()
	binDir := filepath.Join(root, "bin")
	if err := os.MkdirAll(binDir, 0o755); err != nil {
		t.Fatal(err)
	}
	writeFakeServer(t, binDir, []string{"gameserver.exe", "gateway.exe", "admin.exe", "seed.exe", "launcher.exe"})
	if got := resolveServerBinDir(root); got != binDir {
		t.Fatalf("resolveServerBinDir(%q) = %q, want %q", root, got, binDir)
	}
}

func TestDiagnoseServerPackage(t *testing.T) {
	root := t.TempDir()
	bin := filepath.Join(root, "dist", "server-2", "bin")
	if err := os.MkdirAll(bin, 0755); err != nil {
		t.Fatal(err)
	}
	writeFakeServer(t, bin, []string{"gameserver.exe", "gateway.exe", "admin.exe", "seed.exe"})
	writeFakeStaticDB(t, filepath.Dir(bin))
	if got := resolveServerBinDir(root); got != bin {
		t.Fatalf("bundle %q", got)
	}
	path := filepath.Join(filepath.Dir(bin), "config.yaml")
	if err := os.WriteFile(path, []byte("gateway:\n  login_addr: 127.0.0.1:7443\n  realtime_addr: ':9000'\n"), 0600); err != nil {
		t.Fatal(err)
	}
	picked := pickServerConfigPathFor(filepath.Join(root, "join.json"), bin)
	if sum := parseServerConfigSummary(picked); picked != path || !sum.Loaded || sum.LoginAddr != "127.0.0.1:7443" || sum.RealtimeAddr != ":9000" {
		t.Fatalf("gateway %q %+v", picked, sum)
	}
}

func TestDiagnoseListenerDefaultsRequireValidConfig(t *testing.T) {
	path := filepath.Join(t.TempDir(), "config.yaml")
	for _, tc := range []struct {
		yaml  string
		valid bool
	}{
		{"gateway: {}\n", true},
		{"gateway:\n  player_register_enabled: invalid\n", false},
		{"sqlite:\n  path: [invalid]\n", false},
		{"admin:\n  username: [invalid]\n", false},
	} {
		if err := os.WriteFile(path, []byte(tc.yaml), 0600); err != nil {
			t.Fatal(err)
		}
		sum := parseServerConfigSummary(path)
		if sum.Loaded != tc.valid || sum.LoginAddr != ":443" || sum.RealtimeAddr != ":9341" {
			t.Errorf("config %q: %+v", tc.yaml, sum)
		}
	}
}
