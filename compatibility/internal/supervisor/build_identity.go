package supervisor

import (
	"context"
	"encoding/json"
	"io"
	"net/http"
	"sync"
	"time"

	"github.com/OpenFisherCommunity/RF4_HUB/compatibility/internal/buildinfo"
)

// 调用方持有 s.mu。进程退出、收到停止请求、新进程启动时都要清除身份。
func (s *Supervisor) clearBuild(p *proc) {
	p.build = nil
	p.buildRead = time.Time{}
}

// 在锁内登记读取起点，网络请求在锁外完成。即使 PID 被复用，旧进程的
// 请求也不能覆盖新进程的版本，停止期间同样不能恢复已清除的身份。
func (s *Supervisor) readBuild(p *proc) {
	s.mu.Lock()
	if s.stopping || p.stopReq || p.state != StateRunning || p.spec.ObsPort == "" || time.Since(p.buildRead) < 10*time.Second {
		s.mu.Unlock()
		return
	}
	cmd, pid, spec := p.cmd, p.pid, p.spec
	started := time.Now()
	p.buildRead = started
	s.mu.Unlock()

	bi := fetchBuild(normalizeObs(spec.ObsPort), spec.Name, pid)
	s.mu.Lock()
	defer s.mu.Unlock()
	if !s.stopping && !p.stopReq && p.state == StateRunning && p.cmd == cmd && p.pid == pid &&
		p.spec.ObsPort == spec.ObsPort && p.buildRead == started {
		p.build = bi
	}
}

var observationClient = &http.Client{
	Transport:     &http.Transport{MaxIdleConnsPerHost: 1, IdleConnTimeout: 30 * time.Second},
	CheckRedirect: func(*http.Request, []*http.Request) error { return http.ErrUseLastResponse },
}

func fetchBuild(addr, process string, pid int) *BuildInfo {
	ctx, cancel := context.WithTimeout(context.Background(), 2*time.Second)
	defer cancel()
	get := func(path string) (*http.Response, error) {
		req, err := http.NewRequestWithContext(ctx, http.MethodGet, "http://"+addr+path, nil)
		if err != nil {
			return nil, err
		}
		return observationClient.Do(req)
	}
	resp, err := get("/buildinfo")
	if err != nil {
		return nil
	}
	if resp.StatusCode != http.StatusNotFound {
		defer resp.Body.Close()
		if resp.StatusCode != http.StatusOK {
			return nil
		}
		var identity struct {
			Process string `json:"process"`
			PID     int    `json:"pid"`
			BuildInfo
		}
		const maxSize = 4096
		body, err := io.ReadAll(io.LimitReader(resp.Body, maxSize+1))
		if err != nil || len(body) > maxSize || json.Unmarshal(body, &identity) != nil ||
			identity.Process != process || pid <= 0 || identity.PID != pid || identity.Version == "" {
			return nil
		}
		return &identity.BuildInfo
	}
	// 只有确实缺少新端点的旧版服务才回退。身份不符或响应损坏时保留未知状态。
	_ = resp.Body.Close()
	resp, err = get("/metrics")
	if err != nil {
		return nil
	}
	defer resp.Body.Close()
	if resp.StatusCode != http.StatusOK {
		return nil
	}
	body, err := io.ReadAll(io.LimitReader(resp.Body, 1<<20))
	if err != nil {
		return nil
	}
	version, buildts, commit, source, ok := buildinfo.ParseMetric(string(body))
	if !ok || version == "" {
		return nil
	}
	return &BuildInfo{Version: version, BuildTS: buildts, Commit: commit, Source: source}
}

// RefreshBuilds 并发刷新进程身份。状态请求只读快照，不等待观测端口。
func (s *Supervisor) RefreshBuilds() {
	var wg sync.WaitGroup
	for _, name := range s.order {
		wg.Go(func() { s.readBuild(s.procs[name]) })
	}
	wg.Wait()
}
