//go:build windows

package main

import (
	"errors"
	"fmt"
	"path/filepath"
	"strings"
	"time"
)

// The Hub locks the endpoint for this launch. Never replace the saved server.
func launchConfig(base config, server string) (config, string, error) {
	host, port, _, err := normalizeServerInput(server, joinInputPort())
	if err != nil {
		return config{}, "gateway", err
	}
	if err := validateLocalOrLANHost(host); err != nil {
		return config{}, "gateway", err
	}
	game, err := normalizeGamePath(base.GamePath)
	if err != nil {
		return config{}, "game", err
	}
	base.Host, base.Port = host, port
	base.Account = strings.TrimSpace(base.Account)
	base.GamePath = game
	return base, "", nil
}

type launchResult struct {
	FailureCode    string // Fixed Hub protocol status, never a raw error or path.
	InvalidSession bool
	Launched       bool
}

func normalizeGamePath(raw string) (string, error) {
	raw = strings.Trim(strings.TrimSpace(raw), `"`)
	if raw == "" {
		return "", fmt.Errorf("请填写游戏根目录")
	}
	if quickIsGameExe(raw) {
		return raw, nil
	}
	info, ok := quickStat(raw)
	if !ok || !info.IsDir() {
		return "", fmt.Errorf("游戏目录不存在或无法访问（网络盘/离线盘会超时）: %s", raw)
	}
	exe := filepath.Join(raw, "rf4_x64.exe")
	if quickIsGameExe(exe) {
		return exe, nil
	}
	// 防呆兜底：用户选中游戏上级目录（如 steamapps\common）或子目录时自动识别 rf4_x64.exe。
	for _, candidate := range []string{
		filepath.Join(raw, "RussianFishing4", "rf4_x64.exe"),
		filepath.Join(filepath.Dir(raw), "rf4_x64.exe"),
	} {
		if quickIsGameExe(candidate) {
			return candidate, nil
		}
	}
	return "", fmt.Errorf("目录下没有 rf4_x64.exe: %s", raw)
}

func evaluateStartSession(session launcherSession, sessionCfg config, account string, now time.Time, verifyFn func(config, launcherSession) error) error {
	if err := sessionMatches(session, sessionCfg, account, now); err != nil {
		return fmt.Errorf("%s，请重新登录", err.Error())
	}
	if err := verifyFn(sessionCfg, session); err != nil {
		if errors.Is(err, errSessionRevoked) {
			clearLoginSessionCache()
			return errSessionRevoked
		}
		return fmt.Errorf("%w: %w", errGatewayUnavailable, err)
	}
	return nil
}
