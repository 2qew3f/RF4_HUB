//go:build windows

package main

import (
	"crypto/sha256"
	"encoding/json"
	"fmt"
	"os"
	"path/filepath"
	"strings"
	"time"
)

const defaultThemeID = "mono"

// Preserve legacy join.json and per-installation preferences on config writes.
func normalizeThemeID(id string) string {
	id = strings.ToLower(strings.TrimSpace(id))
	switch id {
	case "mono", "light", "emerald", "ocean", "amber", "violet":
		return id
	}
	return defaultThemeID
}
func parseHexColor(s string) (uint32, bool) {
	s = strings.TrimSpace(s)
	s = strings.TrimPrefix(s, "#")
	if len(s) != 6 {
		return 0, false
	}
	var rgb uint32
	for i := 0; i < 6; i++ {
		c := s[i]
		var v uint32
		switch {
		case c >= '0' && c <= '9':
			v = uint32(c - '0')
		case c >= 'a' && c <= 'f':
			v = uint32(c-'a') + 10
		case c >= 'A' && c <= 'F':
			v = uint32(c-'A') + 10
		default:
			return 0, false
		}
		rgb = (rgb << 4) | v
	}
	return 0xFF000000 | rgb, true
}

func normalizeHexColor(s string) string {
	c, ok := parseHexColor(s)
	if !ok {
		return ""
	}
	return formatHexColor(c)
}

func formatHexColor(argb uint32) string {
	return fmt.Sprintf("#%06X", argb&0x00FFFFFF)
}

type uiThemePrefs struct {
	Theme       string `json:"theme,omitempty"`
	AccentColor string `json:"accent_color,omitempty"`
}

// 多份解压包共用用户缓存，但主题和强调色只属于当前安装目录。
func themeCacheDir(cacheDir, exe string) string {
	if cacheDir == "" {
		return ""
	}
	id := sha256.Sum256([]byte(strings.ToLower(filepath.Clean(exe))))
	return filepath.Join(cacheDir, "themes", fmt.Sprintf("%x", id[:12]))
}

func themePrefsPath(cacheDir string) string {
	cacheDir = strings.TrimSpace(cacheDir)
	if cacheDir == "" {
		return ""
	}
	return filepath.Join(cacheDir, "ui_prefs.json")
}

func loadThemePrefs(cacheDir string) (uiThemePrefs, time.Time, bool) {
	p := themePrefsPath(cacheDir)
	if p == "" {
		return uiThemePrefs{}, time.Time{}, false
	}
	info, err := os.Stat(p)
	if err != nil {
		return uiThemePrefs{}, time.Time{}, false
	}
	data, err := os.ReadFile(p)
	if err != nil {
		return uiThemePrefs{}, time.Time{}, false
	}
	var raw uiThemePrefs
	if err := json.Unmarshal([]byte(strings.TrimPrefix(string(data), "\ufeff")), &raw); err != nil {
		return uiThemePrefs{}, time.Time{}, false
	}
	if strings.TrimSpace(raw.Theme) == "" {
		return uiThemePrefs{}, time.Time{}, false
	}
	return uiThemePrefs{
		Theme:       normalizeThemeID(raw.Theme),
		AccentColor: normalizeHexColor(raw.AccentColor),
	}, info.ModTime(), true
}
