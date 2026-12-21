//go:build windows

package main

import (
	"os"
	"path/filepath"
	"sort"
	"strings"

	"gopkg.in/yaml.v3"
)

// Read-only package discovery for local gateway diagnostics.
type serverConfigSummary struct {
	Loaded       bool
	LoginAddr    string
	RealtimeAddr string
}

func parseServerConfigSummary(cfgPath string) serverConfigSummary {
	sum := serverConfigSummary{LoginAddr: ":443", RealtimeAddr: ":9341"}
	data, err := os.ReadFile(cfgPath)
	if err != nil {
		return sum
	}
	// Keep the same YAML type checks before reporting default listeners.
	// Only the two addresses belong in the diagnostic summary.
	var raw struct {
		SQLite struct {
			Path       string `yaml:"path"`
			StaticPath string `yaml:"static_path"`
		} `yaml:"sqlite"`
		Gateway struct {
			LoginAddr             string `yaml:"login_addr"`
			RealtimeAddr          string `yaml:"realtime_addr"`
			LoginAccount          string `yaml:"login_account"`
			LoginPassword         string `yaml:"login_password"`
			PlayerRegisterEnabled bool   `yaml:"player_register_enabled"`
		} `yaml:"gateway"`
		Admin struct {
			HTTPAddr string `yaml:"http_addr"`
			Username string `yaml:"username"`
		} `yaml:"admin"`
	}
	if yaml.Unmarshal(data, &raw) != nil {
		return sum
	}
	sum.Loaded = true
	if addr := strings.TrimSpace(raw.Gateway.LoginAddr); addr != "" {
		sum.LoginAddr = addr
	}
	if addr := strings.TrimSpace(raw.Gateway.RealtimeAddr); addr != "" {
		sum.RealtimeAddr = addr
	}
	return sum
}

// hasAllCoreServerBins 判断目录中是否齐备 4 个核心服务端可执行文件。
func hasAllCoreServerBins(dir string) bool {
	if dir == "" {
		return false
	}
	for _, exe := range []string{"gameserver.exe", "gateway.exe", "admin.exe"} {
		if !fileExists(filepath.Join(dir, exe)) {
			return false
		}
	}
	return fileExists(filepath.Join(dir, "seed.exe"))
}

// hasStaticDBForBinDir 判断服务端二进制目录自身或其父目录下是否存在 server_data/static.sqlite3。
func hasStaticDBForBinDir(binDir string) bool {
	if binDir == "" {
		return false
	}
	return fileExists(filepath.Join(binDir, "server_data", "static.sqlite3")) ||
		fileExists(filepath.Join(filepath.Dir(binDir), "server_data", "static.sqlite3"))
}

// resolveServerBinDir 在当前目录、bin/、dist/server-* 或同级 rf4_server_simulator 中定位服务端二进制目录。
func resolveServerBinDir(baseDir string) string {
	directCandidates := []string{baseDir, filepath.Join(baseDir, "bin")}
	// 1. 优先标准 rf4ss 发布包布局（4 个核心服务端组件 + static.sqlite3 齐备）
	for _, dir := range directCandidates {
		if hasAllCoreServerBins(dir) && hasStaticDBForBinDir(dir) {
			return dir
		}
	}
	// 2. 次选本地 dist/server-* 完整包（倒序取最新）或相邻 rf4_server_simulator 仓库
	if baseDir != "" {
		distDir := filepath.Join(baseDir, "dist")
		if entries, err := os.ReadDir(distDir); err == nil {
			var serverDirs []string
			for _, ent := range entries {
				if ent.IsDir() && strings.HasPrefix(ent.Name(), "server-") {
					serverDirs = append(serverDirs, ent.Name())
				}
			}
			sort.Sort(sort.Reverse(sort.StringSlice(serverDirs)))
			for _, name := range serverDirs {
				d := filepath.Join(distDir, name)
				for _, sub := range []string{d, filepath.Join(d, "bin")} {
					if hasAllCoreServerBins(sub) && hasStaticDBForBinDir(sub) {
						return sub
					}
				}
			}
		}
		sibling := filepath.Join(filepath.Dir(baseDir), "rf4_server_simulator")
		for _, sub := range []string{sibling, filepath.Join(sibling, "bin")} {
			if hasAllCoreServerBins(sub) && hasStaticDBForBinDir(sub) {
				return sub
			}
		}
	}
	// 3. 回退到直接目录中的任意可执行文件（保留半成品提示行为）
	probeBins := []string{"seed.exe", "gameserver.exe", "gateway.exe", "admin.exe", "launcher.exe"}
	for _, dir := range directCandidates {
		if dir == "" {
			continue
		}
		for _, name := range probeBins {
			if fileExists(filepath.Join(dir, name)) {
				return dir
			}
		}
	}
	return baseDir
}

func fileExists(path string) bool {
	st, err := os.Stat(path)
	return err == nil && !st.IsDir()
}

// pickServerConfigPathFor 在 join.json 与服务端二进制目录及其父目录中查找 config.yaml。
func pickServerConfigPathFor(joinJSONPath, binDir string) string {
	var candidates []string
	if joinJSONPath != "" {
		dir := filepath.Dir(joinJSONPath)
		candidates = append(candidates,
			filepath.Join(dir, "config.yaml"),
			filepath.Join(filepath.Dir(dir), "config.yaml"),
		)
	}
	if binDir != "" {
		candidates = append(candidates,
			filepath.Join(binDir, "config.yaml"),
			filepath.Join(filepath.Dir(binDir), "config.yaml"),
		)
	}
	exe := exeDir()
	candidates = append(candidates,
		filepath.Join(exe, "config.yaml"),
		filepath.Join(filepath.Dir(exe), "config.yaml"),
	)
	for _, c := range uniqueStrings(candidates) {
		if fileExists(c) {
			return c
		}
	}
	return ""
}
