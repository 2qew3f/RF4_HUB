//go:build windows

package main

import (
	"encoding/binary"
	"net"
	"strings"
	"testing"
)

func TestDecodeTCP4AndTCP6Listeners(t *testing.T) {
	// IPv4 table: 2 entries, one on port 443 (127.0.0.1 PID 11300) and one on port 8080.
	buf4 := make([]byte, 4+2*24)
	binary.LittleEndian.PutUint32(buf4[:4], 2)
	// Row 0: 127.0.0.1:443 -> PID 11300 (443 = 0x01BB -> network order bytes 0x01, 0xBB -> LE uint32 = 0xBB01)
	copy(buf4[4+4:4+8], net.IPv4(127, 0, 0, 1).To4())
	binary.LittleEndian.PutUint32(buf4[4+8:4+12], 0xBB01)
	binary.LittleEndian.PutUint32(buf4[4+20:4+24], 11300)
	// Row 1: 0.0.0.0:8080 -> PID 999
	binary.LittleEndian.PutUint32(buf4[28+8:28+12], 0x901F)
	binary.LittleEndian.PutUint32(buf4[28+20:28+24], 999)

	got4, err := decodeTCP4Listeners(buf4, 443)
	if err != nil {
		t.Fatalf("decodeTCP4Listeners failed: %v", err)
	}
	if len(got4) != 1 || got4[0].LocalIP != "127.0.0.1" || got4[0].Port != 443 || got4[0].PID != 11300 {
		t.Fatalf("unexpected TCPv4 listeners: %+v", got4)
	}

	// IPv6 table: 1 entry on [::1]:443 -> PID 4567
	buf6 := make([]byte, 4+56)
	binary.LittleEndian.PutUint32(buf6[:4], 1)
	copy(buf6[4:20], net.IPv6loopback.To16())
	binary.LittleEndian.PutUint32(buf6[4+20:4+24], 0xBB01)
	binary.LittleEndian.PutUint32(buf6[4+52:4+56], 4567)

	got6, err := decodeTCP6Listeners(buf6, 443)
	if err != nil {
		t.Fatalf("decodeTCP6Listeners failed: %v", err)
	}
	if len(got6) != 1 || got6[0].LocalIP != "::1" || got6[0].Port != 443 || got6[0].PID != 4567 {
		t.Fatalf("unexpected TCPv6 listeners: %+v", got6)
	}
}

func TestDiagnosePort443OccupierDetection(t *testing.T) {
	origOwner := probePort443Owner
	origTLS := probePort443TLS
	t.Cleanup(func() {
		probePort443Owner = origOwner
		probePort443TLS = origTLS
	})

	clearRuntimeEnv(t)
	t.Setenv("RF4_HUB_LOCAL_ONLY", "1")
	check := func(s diagnoseSummary, level string, parts ...string) {
		t.Helper()
		for _, item := range s.Items {
			if item.level != level {
				continue
			}
			match := true
			for _, part := range parts {
				if !strings.Contains(item.text, part) {
					match = false
					break
				}
			}
			if match {
				return
			}
		}
		t.Fatalf("missing %s %v in report:\n%s", level, parts, s.Report)
	}
	// 1) Local 443 owned by gateway.exe -> ok and names gateway.exe + PID
	probePort443Owner = func(string) port443Owner {
		return port443Owner{
			Listening: true,
			PID:       11300,
			ProcName:  "gateway.exe",
			ExePath:   `E:\rf4\bin\gateway.exe`,
			LocalAddr: "0.0.0.0:443",
			IsServer:  true,
		}
	}
	probePort443TLS = func(string) string { return "ours" }
	s1 := collectDiagnose(diagOptions{Args: []string{"--server", "127.0.0.1:443"}})
	check(s1, "ok", "gateway.exe", "11300")

	// 2) Local 443 occupied by non-server program -> both server & port443 fail, name process + PID + kill hint
	probePort443Owner = func(string) port443Owner {
		return port443Owner{
			Listening: true,
			PID:       4567,
			ProcName:  "vmware-hostd.exe",
			ExePath:   `C:\Program Files (x86)\VMware\vmware-hostd.exe`,
			LocalAddr: "0.0.0.0:443",
			IsServer:  false,
		}
	}
	probePort443TLS = func(string) string { return "other" }
	s2 := collectDiagnose(diagOptions{Args: []string{"--server", "127.0.0.1:443"}})
	check(s2, "fail", "vmware-hostd.exe", "4567", "并非服务端")
	check(s2, "fail", "vmware-hostd.exe", "taskkill /F /PID 4567", "不是服务端占用")

	if !strings.Contains(s2.Report, "vmware-hostd.exe") || !strings.Contains(s2.Report, "4567") {
		t.Fatalf("diagnose report missing occupier details:\n%s", s2.Report)
	}

	// 3) Local 443 occupied by System (PID 4)
	probePort443Owner = func(string) port443Owner {
		return port443Owner{
			Listening: true,
			PID:       4,
			ProcName:  "System",
			LocalAddr: "0.0.0.0:443",
			IsServer:  false,
		}
	}
	s3 := collectDiagnose(diagOptions{Args: []string{"--server", "127.0.0.1:443"}})
	check(s3, "fail", "System", "PID 4")

	// 4) Proxy mode (127.0.0.1:8443) when 443 is occupied by nginx.exe
	probePort443Owner = func(string) port443Owner {
		return port443Owner{
			Listening: true,
			PID:       8899,
			ProcName:  "nginx.exe",
			LocalAddr: "127.0.0.1:443",
			IsServer:  false,
		}
	}
	s4 := collectDiagnose(diagOptions{Args: []string{"--server", "127.0.0.1:8443"}})
	check(s4, "fail", "nginx.exe", "taskkill /F /PID 8899")

	// 5) Local 443 not listening
	probePort443Owner = func(string) port443Owner { return port443Owner{} }
	probePort443TLS = func(string) string { return "none" }
	s5 := collectDiagnose(diagOptions{Args: []string{"--server", "127.0.0.1:443"}})
	check(s5, "fail", "gateway.exe", "443 未监听")
}
