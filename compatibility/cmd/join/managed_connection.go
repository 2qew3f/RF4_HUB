//go:build windows

package main

import (
	"crypto/x509"
	"errors"
	"fmt"
	"net"
	"os"
	"os/exec"
	"path/filepath"
	"regexp"
	"strings"
	"syscall"
	"time"

	"golang.org/x/sys/windows"
)

func managedJoin() bool { return os.Getenv("RF4_HUB_MANAGED") == "1" }

const hubBegin = "# RF4 Hub connection begin"
const hubEnd = "# RF4 Hub connection end"

var hubBlock = regexp.MustCompile("\r\n" + hubBegin + "\r\n([0-9.]+) api\\.rf4game\\.ru\r\n([0-9.]+) api\\.rf4game\\.com\r\n" + hubEnd + "\r\n")
var errConnectionChanged = errors.New("原连接设置有变化，已暂停。请关闭其他登录器后重试。")

// Only remove our complete block. Do not normalize, re-encode, or discard any other byte.
func managedHosts(text, ip string) (string, error) {
	if strings.Contains(text, hubBegin) || strings.Contains(text, hubEnd) {
		m := hubBlock.FindStringSubmatchIndex(text)
		if m == nil || strings.Count(text, hubBegin) != 1 || strings.Count(text, hubEnd) != 1 ||
			text[m[2]:m[3]] != text[m[4]:m[5]] || net.ParseIP(text[m[2]:m[3]]).To4() == nil {
			return text, errConnectionChanged
		}
		text = text[:m[0]] + text[m[1]:]
	}
	if ip == "" {
		return text, nil
	}
	addr := net.ParseIP(ip)
	if addr.To4() == nil || addr.String() != ip || validateLocalOrLANHost(ip) != nil {
		return text, errConnectionChanged
	}
	for _, line := range strings.Split(text, "\n") {
		active, _, _ := strings.Cut(line, "#")
		for i, value := range strings.Fields(active) {
			name := strings.ToLower(strings.TrimSuffix(value, "."))
			if i > 0 && (name == "api.rf4game.ru" || name == "api.rf4game.com") {
				return text, errConnectionChanged
			}
		}
	}
	return text + "\r\n" + hubBegin + "\r\n" + ip + " api.rf4game.ru\r\n" + ip + " api.rf4game.com\r\n" + hubEnd + "\r\n", nil
}

func applyManagedHosts(ip string) error {
	path := hostsPath()
	original, err := os.ReadFile(path)
	if err != nil {
		return err
	}
	updated, err := managedHosts(string(original), ip)
	if err != nil || updated == string(original) {
		return err
	}
	backup := fmt.Sprintf("%s.rf4-backup-%d", path, time.Now().UnixNano())
	if err = os.WriteFile(backup, original, 0600); err != nil {
		return err
	}
	check, err := os.ReadFile(path)
	if err != nil || string(check) != string(original) {
		return errConnectionChanged
	}
	if err = os.WriteFile(path, []byte(updated), 0644); err != nil {
		return err
	}
	check, err = os.ReadFile(path)
	if err != nil || string(check) != updated {
		return errConnectionChanged
	}
	return nil
}

func changeManagedHosts(ip string) error {
	raw, err := os.ReadFile(hostsPath())
	if err != nil {
		return err
	}
	planned, err := managedHosts(string(raw), ip)
	if err != nil || planned == string(raw) {
		return err
	}
	if windows.GetCurrentProcessToken().IsElevated() {
		return applyManagedHosts(ip)
	}
	args := "--hub-restore-hosts"
	if ip != "" {
		args = "--hub-apply-hosts " + ip
	}
	if err = runElevatedArgs(args); err != nil {
		return err
	}
	for i := 0; i < 150; i++ {
		time.Sleep(100 * time.Millisecond)
		if check, err := os.ReadFile(hostsPath()); err == nil && string(check) == planned {
			return nil
		}
	}
	return errConnectionChanged
}

// Track only the leaf certificates actually added by this managed user session.
// Machine trust and existing user trust are never removed.
func rememberManagedCert(cert *x509.Certificate) error {
	dir := resolveSecretCacheDir()
	if dir == "" {
		return errors.New("无法记录本次连接，请检查用户目录权限。")
	}
	return os.WriteFile(filepath.Join(dir, "hub-owned-"+certSHA1(cert)+".der"), cert.Raw, 0600)
}

func restoreManagedConnection() error {
	if !managedJoin() || gameRunning() {
		return nil
	}
	hostErr := changeManagedHosts("")
	dir := resolveSecretCacheDir()
	if dir == "" {
		return errConnectionChanged
	}
	files, err := filepath.Glob(filepath.Join(dir, "hub-owned-*.der"))
	if err != nil {
		return err
	}
	for _, file := range files {
		raw, err := os.ReadFile(file)
		if err != nil {
			return err
		}
		cert, err := x509.ParseCertificate(raw)
		if err != nil || cert.IsCA || cert.VerifyHostname("api.rf4game.ru") != nil ||
			filepath.Base(file) != "hub-owned-"+certSHA1(cert)+".der" {
			return errConnectionChanged
		}
		thumb := certSHA1(cert)
		if certInUserStore(thumb) {
			cmd := exec.Command("certutil.exe", "-delstore", "-user", "Root", thumb)
			cmd.SysProcAttr = &syscall.SysProcAttr{HideWindow: true}
			if cmd.Run() != nil || certInUserStore(thumb) {
				return errConnectionChanged
			}
		}
		if err = os.Remove(file); err != nil {
			return err
		}
	}
	return hostErr
}

func finishManagedConnection() {
	if err := restoreManagedConnection(); err != nil {
		logf("连接还原未完成: %v", err)
		messageBox("连接还原未完成。请打开登录窗口，选择「还原官方配置」重试。", appTitle, mbOK|mbIconError)
	}
}
