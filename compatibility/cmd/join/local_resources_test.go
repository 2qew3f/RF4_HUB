package main

import "testing"

func TestManagedLocalResolution(t *testing.T) {
	t.Setenv("RF4_HUB_MANAGED", "1")
	t.Setenv("RF4_HUB_LOCAL_ONLY", "1")
	for _, host := range []string{"127.0.0.1", "192.168.1.10", "10.0.0.3"} {
		if _, err := resolveHostIP(host); err != nil {
			t.Fatal(err)
		}
	}
	for _, host := range []string{"github.com", "8.8.8.8", "25.1.2.3"} {
		if _, err := resolveHostIP(host); err == nil {
			t.Fatal("external address accepted")
		}
	}
}
