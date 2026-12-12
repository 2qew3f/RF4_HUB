// Loaded with go test -overlay into the pinned simulator's ofcmgateway tests.
// This fixture uses their in-memory test identity and a disposable database.
package ofcmgateway

import (
	"bytes"
	"context"
	"encoding/json"
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"strings"
	"testing"

	"rf4server/internal/config"
	"rf4server/internal/logging"
	"rf4server/internal/ofcmcontent"
	"rf4server/internal/ofcmmod"
	"rf4server/internal/ofcmschema"
	"rf4server/internal/store"
)

func TestHubDeployment(t *testing.T) {
	root := os.Getenv("HUB_FIXTURE")
	if root == "" {
		t.Skip("set HUB_FIXTURE to a disposable dual deployment")
	}
	client, err := ofcmmod.Scan(filepath.Join(root, "client", "Mods", "OFCM"), ofcmmod.ScanOptions{})
	if err != nil || len(client.Packages) != 1 {
		t.Fatal("client package", err)
	}
	mod := client.Packages[0]
	db, err := store.Open(filepath.Join(t.TempDir(), "test.db"))
	if err != nil {
		t.Fatal(err)
	}
	defer db.Close()
	if err = db.Migrate(); err != nil {
		t.Fatal(err)
	}
	if err = ofcmschema.Apply(context.Background(), db.SQL); err != nil {
		t.Fatal(err)
	}
	h, err := New(config.OFCM{Enabled: true, Required: true, ModsDirectory: filepath.Join(root, "server", "ofcm-mods"),
		MaxRequestBytes: 1 << 20, RPCRequestsPerMinute: 20, RPCTimeoutSeconds: 1},
		NewPersistence(db), fakeTokenStore{userID: 1000001}, logging.Discard())
	if err != nil {
		t.Fatal(err)
	}
	submit := func(version string) ofcmcontent.HandshakeResponse {
		req := ofcmcontent.HandshakeRequest{
			APIVersion: ofcmcontent.APIVersion, ClientID: "hub-fixture", ContentHash: strings.Repeat("a", 64),
			Mods: []ofcmcontent.Mod{{ID: mod.Manifest.ID, Version: version, Sides: []string{"client", "server"}, ContractHash: mod.ContractHash}},
		}
		data, err := json.Marshal(req)
		if err != nil {
			t.Fatal(err)
		}
		in := httptest.NewRequest(http.MethodPost, "https://127.0.0.1/ofcm/v1/handshake", bytes.NewReader(data))
		in.Header.Set("Authorization", "Bearer test")
		in.Header.Set("Content-Type", "application/json")
		out := httptest.NewRecorder()
		if !h.HandleHTTP(out, in) {
			t.Fatal("endpoint unavailable")
		}
		var response ofcmcontent.HandshakeResponse
		if err = json.Unmarshal(out.Body.Bytes(), &response); err != nil {
			t.Fatal(err)
		}
		if !response.Accepted && !strings.Contains(out.Body.String(), "mod_version_mismatch") {
			t.Fatalf("unexpected failure %s", out.Body)
		}
		return response
	}
	if submit("mismatch").Accepted {
		t.Fatal("version mismatch accepted")
	}
	if !submit(mod.Manifest.Version).Accepted {
		t.Fatal("compatible combination refused")
	}
}
