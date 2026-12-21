//go:build windows

package main

import (
	"bufio"
	"bytes"
	"crypto/ed25519"
	"crypto/tls"
	"crypto/x509"
	"encoding/json"
	"os"
	"path/filepath"
	"strings"
	"testing"

	"github.com/OpenFisherCommunity/RF4_HUB/compatibility/internal/joinconfig"
)

func TestFavoriteBoundLogin(t *testing.T) {
	f := favoriteLogin{Server: "192.168.2.10:1443", Key: "test-key", Account: "river", Password: "secret"}
	cli := runtimeOverrides{Server: f.Server, ConfigKey: f.Key}
	load := func(surface, world string, cli runtimeOverrides) favoriteLogin {
		request := hubRequest{favoriteLogin: f}
		if surface == "lan" {
			request.Game = "C:\\fixture\\rf4_x64.exe"
		}
		data, err := json.Marshal(request)
		if err != nil {
			t.Fatal(err)
		}
		got, ok := readHubRequest(bufio.NewReader(bytes.NewReader(append(data, '\n'))), surface, world, cli)
		if !ok {
			return favoriteLogin{}
		}
		return got.favoriteLogin
	}
	if load("lan", "", cli) != f || load("hub", "abc", cli).Password != "" {
		t.Fatal("surface")
	}
	if load("lan", "", runtimeOverrides{Server: f.Server, ConfigKey: "other"}).Password != "" {
		t.Fatal("key")
	}
	if load("lan", "", runtimeOverrides{Server: "192.168.2.11:1443", ConfigKey: f.Key}).Password != "" {
		t.Fatal("server")
	}
	res := runtimeConfig{Config: config{Host: "192.168.2.10", Port: 1443, certPEM: []byte("fixture")}, Sources: configSources{Cert: sourceRemote, Key: sourceCLI}}
	if !f.accepts(res) {
		t.Fatal("verified target rejected")
	}
	res.Sources.Cert = sourceCache
	if f.accepts(res) {
		t.Fatal("cached certificate is insufficient")
	}
	res.Sources.Cert = sourceRemote
	res.Config.Port = 443
	if f.accepts(res) {
		t.Fatal("changed port")
	}
	f.Server, f.World, f.Key = "127.0.0.1:443", "abc", ""
	cli = runtimeOverrides{Server: f.Server}
	if load("hub", "abc", cli) != f || load("hub", "def", cli).Password != "" || load("lan", "", cli).Password != "" {
		t.Fatal("world binding")
	}
	res.Config.Host, res.Sources.Key = "127.0.0.1", sourceLocal
	if !f.accepts(res) {
		t.Fatal("managed world rejected")
	}
	for _, source := range []string{sourceLocal, sourceCache, sourceBuiltin} {
		res.Sources.Cert = source
		if f.accepts(res) {
			t.Fatal("unsigned or stale world identity", source)
		}
	}
}

func TestHubSessionRejectsInvalidInput(t *testing.T) {
	t.Setenv("RF4_HUB_MANAGED", "1")
	t.Setenv("RF4_HUB_SURFACE", "lan")
	t.Setenv("RF4_HUB_WORLD_ID", "")
	r := hubRequest{favoriteLogin: favoriteLogin{Server: "192.168.1.8:443", Account: "angler", Password: "private", Key: "test"}, Game: "C:\\fixture\\rf4_x64.exe"}
	data, err := json.Marshal(r)
	if err != nil {
		t.Fatal(err)
	}
	args := []string{"--server", r.Server, "--config-key", r.Key}
	for _, input := range []string{string(data), strings.Repeat(" ", 16384) + string(data) + "\n", strings.Replace(string(data), r.Server, "192.168.1.9:443", 1) + "\n"} {
		var output strings.Builder
		if code := serveHubSession(strings.NewReader(input), &output, args); code != 1 || output.String() != "RF4HUB/1 ready\nRF4HUB/1 invalid\n" {
			t.Fatal("invalid request did not produce only fixed protocol statuses")
		}
	}
}

func TestSavedLoginSignedRoom(t *testing.T) {
	clearRuntimeEnv(t)
	t.Setenv("RF4_HUB_MANAGED", "1")
	server, priv, _, _ := newSignedJoinServer(t, "192.168.2.10", 1443, "CN")
	key := joinconfig.EncodePublicKey(priv.Public().(ed25519.PublicKey))
	resolver := runtimeResolver{exeDir: t.TempDir(), cacheDir: t.TempDir(), client: server.Client()}
	for _, solo := range []bool{true, false} {
		cli := runtimeOverrides{Server: "192.168.2.10:1443", ConfigURL: server.URL + joinconfig.EndpointPath, ConfigKey: key}
		f := favoriteLogin{Server: cli.Server, Key: key, Password: "fixture"}
		local := packagedDefaults()
		if solo {
			local.ConfigKey, local.configKeyFromLocal = key, true
			cli.Server, cli.ConfigKey = "127.0.0.1:443", ""
			f.Server, f.World, f.Key = cli.Server, "world", ""
		}
		resolved, err := resolver.resolve(local, cli, true)
		if err != nil || !f.accepts(resolved) {
			t.Fatal("verified signed login", solo, resolved.Sources.Cert, resolved.Sources.Key, err)
		}
		// Repeat the actual resolution using a key that did not sign the reply.
		changed := cli
		changed.ConfigKey = joinconfig.EncodePublicKey(ed25519.PublicKey(make([]byte, ed25519.PublicKeySize)))
		mismatch, _ := resolver.resolve(local, changed, false)
		if f.accepts(mismatch) {
			t.Fatal("changed signing key accepted")
		}
		settings, err := loginTLSConfig(resolved.Config)
		if err != nil || settings.VerifyConnection == nil {
			t.Fatal("missing pin", err)
		}
		if settings.VerifyConnection(tls.ConnectionState{PeerCertificates: []*x509.Certificate{server.Certificate()}}) != nil ||
			settings.VerifyConnection(tls.ConnectionState{PeerCertificates: []*x509.Certificate{{Raw: []byte("other")}}}) == nil {
			t.Fatal("leaf pin")
		}
	}
}

// Optional integration probe started by the isolated Hub test executable.
func TestHubFavoritePipe(t *testing.T) {
	if os.Getenv("RF4_HUB_TEST_PIPE") != "1" {
		t.Skip("requires Hub test parent")
	}
	if !managedJoin() || os.Getenv("RF4_HUB_LOGIN_PIPE") != "1" || os.Getenv("RF4_HUB_SURFACE") != "lan" {
		t.Fatal("missing pipe environment")
	}
	cli := runtimeOverrides{Server: "192.168.3.4:1443", ConfigKey: os.Getenv("RF4_HUB_TEST_KEY")}
	got, ok := readHubRequest(bufio.NewReader(os.Stdin), os.Getenv("RF4_HUB_SURFACE"), os.Getenv("RF4_HUB_WORLD_ID"), cli)
	want := favoriteLogin{Server: "192.168.3.4:1443", Key: os.Getenv("RF4_HUB_TEST_KEY"), Account: "alice", Password: "管道测试 & < >"}
	if !ok {
		t.Fatal("production pipe parser rejected request")
	}
	if got.favoriteLogin != want {
		t.Fatal("favorite mismatch")
	}
	if !filepath.IsAbs(got.Game) || !strings.EqualFold(filepath.Base(got.Game), "rf4_x64.exe") {
		t.Fatalf("game path mismatch: %q", got.Game)
	}
}
