package main

import (
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"

	"github.com/OpenFisherCommunity/RF4_HUB/compatibility/internal/supervisor"
)

func TestActionHandlerDuringMigration(t *testing.T) {
	for _, tc := range []struct {
		action, name string
		stopAll      bool
	}{
		{"start", "", false},
		{"start", "admin", false},
		{"restart", "", true},
		{"restart", "admin", false},
	} {
		t.Run(tc.action+"/"+tc.name, func(t *testing.T) {
			a, _ := guardTestApp(t, t.TempDir())
			a.migrateMu.Lock()
			defer a.migrateMu.Unlock()
			rr := httptest.NewRecorder()
			req := httptest.NewRequest(http.MethodPost, "/api/"+tc.action+"?name="+tc.name, nil)
			a.actionHandler(tc.action)(rr, req)
			if rr.Code != http.StatusInternalServerError || !strings.Contains(rr.Body.String(), "迁移正在进行中") {
				t.Fatalf("迁移期间应阻止启动: %d %s", rr.Code, rr.Body.String())
			}
			lines, _ := a.sup.Logs("_launcher", 0)
			if stopped := strings.Contains(strings.Join(lines, "\n"), "停止 gateway"); stopped != tc.stopAll {
				t.Fatalf("仅整组重启应在迁移检查前停服: %v", lines)
			}
		})
	}
}

// name 直接来自 query，未知进程名应回 404 而不是 500，面板才能当成参数错误提示。
func TestActionHandlerUnknownProcessReturns404(t *testing.T) {
	a := &app{sup: supervisor.New(t.TempDir(), "config.yaml", "")}
	for _, action := range []string{"start", "stop", "restart"} {
		rr := httptest.NewRecorder()
		req := httptest.NewRequest(http.MethodPost, "/api/"+action+"?name=不存在的进程", nil)
		a.actionHandler(action)(rr, req)
		if rr.Code != http.StatusNotFound {
			t.Fatalf("%s 未知进程 code=%d, want 404; body=%s", action, rr.Code, rr.Body.String())
		}
	}
}
