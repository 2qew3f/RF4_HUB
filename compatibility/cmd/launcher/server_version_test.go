package main

import (
	"github.com/OpenFisherCommunity/RF4_HUB/compatibility/internal/supervisor"
	"net/http"
	"net/http/httptest"
	"testing"
)

func TestServerVersionNeverUsesAssistant(t *testing.T) {
	var list []supervisor.ProcInfo
	for _, name := range []string{"gameserver", "admin", "gateway"} {
		list = append(list, supervisor.ProcInfo{Name: name, State: supervisor.StateRunning, RunningBuild: &supervisor.BuildInfo{Version: "v0.1.13", Commit: "abcd123"}})
	}
	if serverVersion(list) != "v0.1.13" || serverVersion(list[:2]) != "unknown" {
		t.Fatal("missing or wrong identity")
	}
	list[1].RunningBuild.OverlayCommit = "ofcm-a"
	if serverVersion(list) != "mixed" {
		t.Fatal("mixed standard and enhanced components accepted")
	}
	for _, p := range list {
		p.RunningBuild.OverlayCommit = "ofcm-a"
		p.RunningBuild.OverlayAPI = "0.9.0"
	}
	if serverVersion(list) != "v0.1.13" {
		t.Fatal("overlay must not replace the server version")
	}
	list[1].RunningBuild.OverlayAPI = "0.8.0"
	if serverVersion(list) != "mixed" || serverVersion(list[:2]) != "unknown" {
		t.Fatal("mixed or incomplete overlay set misidentified")
	}
	list[1].RunningBuild.OverlayAPI = "0.9.0"
	list[1].RunningBuild.Commit = "abcdef0"
	if serverVersion(list) != "mixed" {
		t.Fatal("mixed build accepted")
	}
	list[1].RunningBuild = nil
	if serverVersion(list) != "unknown" {
		t.Fatal("guessed missing build")
	}
}

func TestManagedPanelOnlyAcceptsHubControls(t *testing.T) {
	handler := (&app{hubManaged: true}).panelHandler(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) { w.WriteHeader(204) }))
	for _, c := range []struct {
		path string
		hub  bool
		code int
	}{
		{"/api/start", false, 403}, {"/api/start", true, 204}, {"/api/stop", true, 403}, {"/api/hosts", false, 403},
		{"/api/admin/retry", true, 204}, {"/admin/api/login", false, 204},
	} {
		req := httptest.NewRequest("POST", c.path, nil)
		if c.hub {
			req.Header.Set("X-RF4-Hub", "1")
		}
		w := httptest.NewRecorder()
		handler.ServeHTTP(w, req)
		if w.Code != c.code {
			t.Fatalf("%s: %d", c.path, w.Code)
		}
	}
}
