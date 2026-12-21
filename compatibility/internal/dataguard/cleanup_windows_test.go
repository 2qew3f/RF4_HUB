package dataguard

import (
	"errors"
	"os"
	"path/filepath"
	"strings"
	"testing"

	"golang.org/x/sys/windows"
)

func TestReplacementCleanupErrorContext(t *testing.T) {
	dir, g := mkData(t)
	g.BackupRoot = filepath.Join(dir, "archive")
	writeFile(t, g.DBPath(), "current")
	snap, err := g.Backup()
	if err != nil {
		t.Fatal(err)
	}
	source := t.TempDir()
	writeFile(t, filepath.Join(source, g.DBName), "import")

	// 禁止删除主库，确保两个入口都在清理阶段失败。
	path, err := windows.UTF16PtrFromString(g.DBPath())
	if err != nil {
		t.Fatal(err)
	}
	handle, err := windows.CreateFile(path, windows.GENERIC_READ, windows.FILE_SHARE_READ,
		nil, windows.OPEN_EXISTING, windows.FILE_ATTRIBUTE_NORMAL, 0)
	if err != nil {
		t.Fatal(err)
	}
	defer windows.CloseHandle(handle)

	check := func(err error, prefix string) {
		t.Helper()
		var cause *os.PathError
		if !errors.As(err, &cause) || !strings.HasPrefix(err.Error(), prefix+g.DBName+": ") {
			t.Fatalf("清理失败应保留操作、文件名和底层错误: %v", err)
		}
		if data, err := os.ReadFile(filepath.Join(snap.Dir, g.DBName)); err != nil || string(data) != "current" {
			t.Fatalf("备份被改动: %q, %v", data, err)
		}
	}
	check(g.RestoreExact(snap), "清理当前 data 文件 ")
	check(g.ImportFrom(source), "清理当前存档 ")
}
