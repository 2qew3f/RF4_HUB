package supervisor

import (
	"os"
	"path/filepath"
	"testing"

	"github.com/OpenFisherCommunity/RF4_HUB/compatibility/internal/dataguard"
)

// A failed seed may already have replayed a foreign WAL into the main file.
func TestPrepareSeedRetryRestoresOriginalBeforeRepair(t *testing.T) {
	for _, tc := range []struct {
		message, busy string
		retry         bool
	}{
		{"malformed database schema", "", true},
		{"database disk image is malformed", "", true},
		{"malformed JSON", "", false},
		{"database disk image is malformed", "server running", false},
	} {
		t.Run(tc.message+tc.busy, func(t *testing.T) {
			dir := t.TempDir()
			db := filepath.Join(dir, "custom.db")
			write := func(path, body string) {
				t.Helper()
				if err := os.WriteFile(path, []byte(body), 0600); err != nil {
					t.Fatal(err)
				}
			}
			write(db, "old")
			write(db+"-wal", "progress")
			guard, err := dataguard.New(dir, filepath.Base(db), "")
			if err != nil {
				t.Fatal(err)
			}
			snap, err := guard.Prepare()
			if err != nil {
				t.Fatal(err)
			}
			write(db, "live")
			if tc.retry {
				if err := os.Remove(db + "-wal"); err != nil {
					t.Fatal(err)
				}
			}
			retry, err := PrepareSeedRetry(guard, snap, []byte(tc.message), func() string { return tc.busy })
			if retry != tc.retry || (err != nil) != (tc.busy != "") {
				t.Fatalf("retry=%v err=%v", retry, err)
			}
			want := "live"
			if retry {
				want = "old"
			}
			if got, err := os.ReadFile(db); err != nil || string(got) != want {
				t.Fatalf("db=%q err=%v", got, err)
			}
			wal, err := os.ReadFile(db + "-wal")
			if retry && !os.IsNotExist(err) || !retry && (err != nil || string(wal) != "progress") {
				t.Fatalf("wal=%q err=%v", wal, err)
			}
		})
	}
}
