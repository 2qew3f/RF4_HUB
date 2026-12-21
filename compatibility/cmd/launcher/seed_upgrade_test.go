//go:build windows

package main

import (
	"bytes"
	"encoding/json"
	"os"
	"path/filepath"
	"testing"

	"github.com/OpenFisherCommunity/RF4_HUB/compatibility/internal/supervisor"
)

// 只使用发布包的二进制和静态库，所有可写数据均在测试临时目录。
func TestSeedReleaseUpgrade(t *testing.T) {
	old, next := os.Getenv("RF4HUB_OLD_RELEASE"), os.Getenv("RF4HUB_NEW_RELEASE")
	if old == "" || next == "" {
		t.Skip("需要 RF4HUB_OLD_RELEASE 和 RF4HUB_NEW_RELEASE 两个发布包的绝对路径")
	}
	seed := func(root, release string) {
		t.Helper()
		a, log := guardTestApp(t, filepath.Join(root, "data"))
		static, err := filepath.Abs(filepath.Join(release, "server_data", "static.sqlite3"))
		if err != nil {
			t.Fatal(err)
		}
		cfg, err := json.Marshal(map[string]any{"sqlite": map[string]string{"path": a.cfg.SQLite.Path, "static_path": static}})
		if err != nil {
			t.Fatal(err)
		}
		if err := os.WriteFile(a.cfgPath, cfg, 0600); err != nil {
			t.Fatal(err)
		}
		a.sup = supervisor.New(filepath.Join(release, "bin"), a.cfgPath, "")
		a.sup.SetWorkDir(root)
		a.sup.SetEnv([]string{"RF4_SQLITE_STATIC_PATH=" + static, "RF4_SQLITE_PATH=" + a.cfg.SQLite.Path})
		if err := a.prepareServer(); err != nil {
			t.Fatalf("%s: %v: %v", release, err, log.lines)
		}
	}
	root := t.TempDir()
	seed(root, old)
	before, err := os.ReadFile(filepath.Join(root, "data", "rf4server.db"))
	if err != nil || len(before) == 0 {
		t.Fatalf("旧库不可用: %v", err)
	}
	// 模拟 Windows 合并复制：覆盖旧包提供的文件，保留新版独有的文件。
	started := t.TempDir()
	seed(started, next)
	entries, err := os.ReadDir(filepath.Join(root, "data"))
	if err != nil {
		t.Fatal(err)
	}
	for _, entry := range entries {
		if entry.IsDir() {
			continue
		}
		b, err := os.ReadFile(filepath.Join(root, "data", entry.Name()))
		if err != nil {
			t.Fatal(err)
		}
		if err := os.WriteFile(filepath.Join(started, "data", entry.Name()), b, 0600); err != nil {
			t.Fatal(err)
		}
	}
	seed(started, next)
	seed(root, next)
	seed(root, next)
	snaps, err := filepath.Glob(filepath.Join(root, "data", "backups", "data-*", "rf4server.db"))
	if err != nil || len(snaps) != 2 {
		t.Fatalf("快照: %v %v", snaps, err)
	}
	for _, path := range snaps {
		if b, err := os.ReadFile(path); err == nil && bytes.Equal(b, before) {
			return
		}
	}
	t.Fatal("未保留升级前的旧主库")
}
