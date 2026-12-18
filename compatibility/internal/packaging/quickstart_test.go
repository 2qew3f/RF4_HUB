package packaging

import (
	"os"
	"path/filepath"
	"regexp"
	"strings"
	"testing"
)

// 正式版、预览版和本地装配都使用同一个组件打包脚本。
const (
	quickstartTemplate = "../../tools/quickstart.txt"
	localPackScript    = "../../tools/package-launcher.ps1"
)

func readRepoFile(t *testing.T, rel string) string {
	t.Helper()
	b, err := os.ReadFile(filepath.FromSlash(rel))
	if err != nil {
		t.Fatalf("读 %s: %v", rel, err)
	}
	return string(b)
}

// TestQuickstartDoesNotTellUsersToDeleteWAL 快速开始不能教用户手工删 -wal/-shm。
//
// 评审 P1 指出的原文是「退出程序，删掉 data\rf4server.db-wal 和 rf4server.db-shm，
// 再启动」。这句话把一个可能导致进度丢失的动作写成了通用排障步骤。
//
// 判据按「句子」判断而不是整篇关键词匹配：正文里合法地提到旁路文件是必要的
// （要讲清成因），只有**同一句里同时出现旁路文件和「让用户执行删除」**才算违规。
// 这样「不要手工删除 data\rf4server.db-wal」这类否定句不会被误伤。
func TestQuickstartDoesNotTellUsersToDeleteWAL(t *testing.T) {
	text := readRepoFile(t, quickstartTemplate)

	sidecar := regexp.MustCompile(`(?i)(-wal|-shm|旁路文件|\bwal\b)`)
	// 删除类动词。不含「清理」「备份」「还原」——讲「启动器会清理并重试」
	// 是合法的自动流程说明，判据靠后面的「执行者」再区分。
	deleteVerb := regexp.MustCompile(`删|移除|清掉|清空`)
	// 否定语义：出现即认为这句是在劝阻，不是指导。
	negation := regexp.MustCompile(`不要|不得|不能|不会|无需|不必|别|禁止|切勿|严禁`)
	// 自动执行主体：动作由启动器做，不是让用户做。
	agent := regexp.MustCompile(`启动器|launcher|自动|程序会`)

	for _, line := range strings.Split(text, "\n") {
		trimmed := strings.TrimSpace(line)
		if trimmed == "" || !sidecar.MatchString(trimmed) || !deleteVerb.MatchString(trimmed) {
			continue
		}
		if negation.MatchString(trimmed) || agent.MatchString(trimmed) {
			continue
		}
		t.Errorf("快速开始在教用户自己删旁路文件（同句没有任何否定/自动语义）：%q", trimmed)
	}

	// 必须给出正确出路，而不是只说「别删」。
	for _, want := range []string{"不要手工删除", "启动器"} {
		if !strings.Contains(text, want) {
			t.Errorf("快速开始的 malformed 排障缺少 %q（应说明不要手删、交给启动器）", want)
		}
	}
}

func TestQuickstartHasNoDeadDocLinks(t *testing.T) {
	text := readRepoFile(t, quickstartTemplate)
	packer := strings.ReplaceAll(readRepoFile(t, localPackScript), "\\", "/")
	refs := regexp.MustCompile(`docs[\\/]([A-Za-z0-9._-]+\.md)`)
	for _, m := range refs.FindAllStringSubmatch(text, -1) {
		if !strings.Contains(packer, "docs/"+m[1]) {
			t.Errorf("快速开始引用了未打包的文档 %s", m[1])
		}
	}
	for _, m := range refs.FindAllStringSubmatch(packer, -1) {
		if _, err := os.Stat(filepath.Join("..", "..", "docs", m[1])); err != nil {
			t.Errorf("文档 %s 不存在: %v", m[1], err)
		}
	}
}

func TestHubPackagingPaths(t *testing.T) {
	for path, required := range map[string][]string{
		"../../../.github/workflows/windows.yml":   {"./scripts/build.ps1", "publish-preview.cjs"},
		"../../../scripts/build.ps1":               {"build-compatibility.ps1", "Join-Path $clean 'compatibility'", "快速开始"},
		"../../../scripts/build-compatibility.ps1": {"tools/package-launcher.ps1"},
		localPackScript:                            {"tools/quickstart.txt", "0x5FEB, 0x901F, 0x5F00, 0x59CB", "build.ps1"},
		quickstartTemplate:                         {"RF4Hub.exe", "加入朋友", "作为房主"},
	} {
		body := strings.ReplaceAll(readRepoFile(t, path), "\\", "/")
		for _, want := range required {
			if !strings.Contains(body, want) {
				t.Errorf("%s 缺少 %q", path, want)
			}
		}
		if path != quickstartTemplate && strings.Contains(body, "升级前请停服") {
			t.Errorf("%s 内联了快速开始正文", path)
		}
		if path == quickstartTemplate && strings.Contains(strings.ToLower(body), ".cmd") {
			t.Error("快速开始不应引导玩家运行命令脚本")
		}
	}
}

// TestQuickstartTemplateIsCommittable 模板必须真的能入库。
//
// 踩过的坑：.gitignore 里有 `tools/*` 白名单规则（只放行 *.ps1 / *.py 等），
// 新增 tools/quickstart.txt 时它被静默忽略了。本地测试全绿、打包冒烟也过，
// 但一提交根本不带上——CI 与别人克隆下来直接找不到模板。
// 这种「本地能跑、仓库里没有」的失败必须由测试拦住，不能靠人记得看 git status。
func TestQuickstartTemplateIsCommittable(t *testing.T) {
	if _, err := os.Stat(filepath.FromSlash(quickstartTemplate)); err != nil {
		t.Fatalf("快速开始模板不存在：%s（%v）", quickstartTemplate, err)
	}
	// 用 .gitignore 自身的内容判断，不依赖 git 可执行文件（CI 上不保证有 git，
	// 也不该为了一个纯文本契约去起子进程）。
	body := readRepoFile(t, "../../.gitignore")
	var whitelisted bool
	for _, line := range strings.Split(body, "\n") {
		line = strings.TrimSpace(line)
		if line == "!tools/*.txt" {
			whitelisted = true
		}
	}
	if !whitelisted {
		t.Fatal(".gitignore 没有放行 tools/*.txt；tools/quickstart.txt 会被 tools/* 规则忽略，" +
			"导致模板进不了仓库而 CI/新克隆拿不到")
	}
}
