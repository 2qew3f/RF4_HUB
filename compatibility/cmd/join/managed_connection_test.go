//go:build windows

package main

import (
	"strings"
	"testing"

	"golang.org/x/sys/windows"
)

func TestRestrictedLaunchLabel(t *testing.T) {
	for label, want := range map[string]bool{
		"S-1-16-0": true, "S-1-16-4096": true, "S-1-16-8192": false, "S-1-16-12288": false,
	} {
		sid, err := windows.StringToSid(label)
		if err != nil {
			t.Fatal(err)
		}
		if restrictedLabel(sid) != want {
			t.Errorf("unexpected integrity decision for %s", label)
		}
	}
}

func TestManagedHostsPreserveOtherChanges(t *testing.T) {
	for _, source := range []string{"", "# comment\n", "127.0.0.1 localhost\r\n", "# 10.0.0.1 api.rf4game.ru\n\n"} {
		next, err := managedHosts(source, "192.168.1.2")
		if err != nil {
			t.Fatal(err)
		}
		again, err := managedHosts(next, "192.168.1.2")
		if err != nil || again != next {
			t.Fatal("not idempotent")
		}
		after, err := managedHosts(next+"# other change\n", "")
		if err != nil || after != source+"# other change\n" {
			t.Fatalf("lost unrelated lines: %q", after)
		}
	}
	for _, existing := range []string{"192.168.1.2 example api.rf4game.ru # third-party", "127.0.0.1 API.RF4GAME.COM.", hubBegin + "\nmodified\n" + hubEnd} {
		if next, err := managedHosts(existing, "127.0.0.1"); err == nil || next != existing {
			t.Fatal("overwrote conflict")
		}
	}
}

func TestTicketRequiresLockedEndpointAndAccount(t *testing.T) {
	req := hubRequest{favoriteLogin: favoriteLogin{Server: "127.0.0.1:443", World: "world", Account: "guest"}, Ticket: strings.Repeat("a", 64)}
	cli := runtimeOverrides{Server: req.Server}
	if !req.valid("hub", "world", cli) {
		t.Fatal("host cannot join")
	}
	for _, change := range []func(*hubRequest){
		func(r *hubRequest) { r.Server = "192.168.1.20:443" },
		func(r *hubRequest) { r.Account = "" },
		func(r *hubRequest) { r.Password = "secret" },
		func(r *hubRequest) { r.Ticket = "temporary" },
	} {
		bad := req
		change(&bad)
		if bad.valid("hub", "world", cli) {
			t.Fatal("invalid ticket request accepted")
		}
	}
}
