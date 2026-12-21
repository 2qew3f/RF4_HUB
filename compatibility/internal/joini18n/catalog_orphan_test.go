package joini18n

import (
	"os"
	"path/filepath"
	"strconv"
	"strings"
	"testing"
)

// Only production join sources count. A test mentioning a retired key must
// not keep the corresponding translation alive.
func TestCatalogHasNoOrphanKeys(t *testing.T) {
	files, err := filepath.Glob(filepath.Join("..", "..", "cmd", "join", "*.go"))
	if err != nil {
		t.Fatal(err)
	}
	var body strings.Builder
	for _, file := range files {
		if strings.HasSuffix(file, "_test.go") {
			continue
		}
		src, err := os.ReadFile(file)
		if err != nil {
			t.Fatal(err)
		}
		body.Write(src)
		body.WriteByte('\n')
	}
	const known = "RF4 诊断报告"
	if _, ok := catalog[known]; !ok || !strings.Contains(body.String(), strconv.Quote(known)) {
		t.Fatalf("缺少诊断报告基准键 %q", known)
	}
	for key := range catalog {
		if !strings.Contains(body.String(), strconv.Quote(key)) {
			t.Errorf("未使用的翻译: %q", key)
		}
	}
}

func TestCatalogHasNoStaleWALDeletionText(t *testing.T) {
	for source, item := range catalog {
		if !strings.Contains(source, "删掉它们") {
			continue
		}
		t.Errorf("翻译表仍有「删掉它们」这条让用户删 WAL 的旧文案: %q → %+v", source, item)
	}
}
