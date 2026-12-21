//go:build windows

package main

import (
	"encoding/json"
	"fmt"
	"path/filepath"
	"testing"
)

func TestThemeNormalizationAndHexParsing(t *testing.T) {
	if got := normalizeThemeID(""); got != defaultThemeID {
		t.Fatalf("empty theme ID -> %q, want %q", got, defaultThemeID)
	}
	if got := normalizeThemeID("UNKNOWN"); got != defaultThemeID {
		t.Fatalf("unknown theme ID -> %q, want %q", got, defaultThemeID)
	}
	if got := normalizeThemeID("LIGHT"); got != "light" {
		t.Fatalf("LIGHT -> %q, want light", got)
	}

	if got := normalizeHexColor("38bdf8"); got != "#38BDF8" {
		t.Fatalf("normalizeHexColor(38bdf8) = %q, want #38BDF8", got)
	}
	if got := normalizeHexColor(" #a78bfa "); got != "#A78BFA" {
		t.Fatalf("normalizeHexColor(#a78bfa) = %q, want #A78BFA", got)
	}
	for _, bad := range []string{"", "#12345", "#1234567", "#ZZZZZZ"} {
		if got := normalizeHexColor(bad); got != "" {
			t.Fatalf("invalid hex %q -> %q, want empty", bad, got)
		}
	}
}

func TestConfigPersistsThemeSettings(t *testing.T) {
	t.Setenv("LOCALAPPDATA", t.TempDir())

	dir := t.TempDir()
	path := filepath.Join(dir, "join.json")
	cfg := config{Cert: "server.crt", Region: "CN", Theme: "violet", AccentColor: "#38BDF8"}
	if err := saveConfigAt(path, cfg, dir); err != nil {
		t.Fatal(err)
	}
	loaded, _ := loadConfigAt(path, dir)
	if loaded.Theme != "violet" || loaded.AccentColor != "#38BDF8" {
		t.Fatalf("loaded theme=%q accent=%q, want violet/#38BDF8", loaded.Theme, loaded.AccentColor)
	}
}

func TestLegacyThemePrefsWithoutExplicitTheme(t *testing.T) {
	exe := t.TempDir()
	cache := t.TempDir()
	sidecar := filepath.Join(exe, "join.json")

	// 存在旁注 join.json 但未写 theme 字段时，读取 ui_prefs.json 恢复用户上次设置的主题。
	if err := saveConfigAt(sidecar, config{Cert: "server.crt", Region: "CN"}, exe); err != nil {
		t.Fatal(err)
	}
	if err := saveThemePrefs(themeCacheDir(cache, exe), "ocean", "#38BDF8"); err != nil {
		t.Fatal(err)
	}
	loaded, _ := loadConfigWithPrefs(sidecar, exe, cache)
	if loaded.Theme != "ocean" || loaded.AccentColor != "#38BDF8" {
		t.Fatalf("expected ui_prefs fallback over unthemed sidecar, got theme=%q accent=%q", loaded.Theme, loaded.AccentColor)
	}
}

func TestNewInstallationStartsMonoWithSharedCache(t *testing.T) {
	cache, old, fresh := t.TempDir(), t.TempDir(), t.TempDir()
	shared := filepath.Join(cache, "join.json")
	if err := saveConfigAt(shared, config{Theme: "amber", AccentColor: "#FB7185", Account: "player"}, old); err != nil {
		t.Fatal(err)
	}
	for _, dir := range []string{cache, themeCacheDir(cache, old)} {
		if err := saveThemePrefs(dir, "ocean", "#38BDF8"); err != nil {
			t.Fatal(err)
		}
	}
	cfg, _ := loadConfigWithPrefs(shared, fresh, cache)
	if cfg.Theme != "mono" || cfg.AccentColor != "" || cfg.Account != "player" {
		t.Fatalf("新包未独立使用黑白主题: %q %q", cfg.Theme, cfg.AccentColor)
	}
	cfg, _ = loadConfigWithPrefs(shared, old, cache)
	if cfg.Theme != "ocean" || cfg.AccentColor != "#38BDF8" {
		t.Fatal("同一安装目录应保留用户的主题和强调色")
	}
	sidecar := filepath.Join(fresh, "join.json")
	if err := saveConfigAt(sidecar, config{Theme: "violet"}, fresh); err != nil {
		t.Fatal(err)
	}
	if cfg, _ := loadConfigWithPrefs(sidecar, fresh, cache); cfg.Theme != "violet" {
		t.Fatal("不能覆盖安装目录中明确设置的主题")
	}
}

func saveThemePrefs(cacheDir, themeID, accentHex string) error {
	p := themePrefsPath(cacheDir)
	if p == "" {
		return fmt.Errorf("主题偏好缓存目录为空")
	}
	data, err := json.MarshalIndent(uiThemePrefs{
		Theme:       normalizeThemeID(themeID),
		AccentColor: normalizeHexColor(accentHex),
	}, "", "  ")
	if err != nil {
		return err
	}
	return writeRuntimeFile(p, append(data, '\n'))
}
