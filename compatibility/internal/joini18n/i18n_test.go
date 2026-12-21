package joini18n

import (
	"strings"
	"testing"
	"unicode"
)

func TestResolvePrecedenceAndLocaleTags(t *testing.T) {
	cases := []struct {
		cli, env, saved, system, want string
	}{
		{"fr", "en", "ru", "zh", "fr"},
		{"", "en-US", "fr", "ru", "en"},
		{"", "", "fr-FR", "ru", "fr"},
		{"", "", "", "ru-RU", "ru"},
		{"", "", "", "pt-BR", "pt"},
		{"", "", "", "ja-JP", "zh"},
		{"", "", "", "de-DE", "zh"},
	}
	for _, tc := range cases {
		if got := Resolve(tc.cli, tc.env, tc.saved, tc.system); got != tc.want {
			t.Fatalf("Resolve(%q,%q,%q,%q)=%q, want %q",
				tc.cli, tc.env, tc.saved, tc.system, got, tc.want)
		}
	}
}

func TestReconcileStartupLanguage(t *testing.T) {
	cases := []struct {
		name                       string
		savedLanguage, savedSystem string
		currentSystem              string
		wantLanguage, wantSystem   string
		wantChanged                bool
	}{
		{
			name:          "旧配置初始化系统基准但保留手动语言",
			savedLanguage: "fr",
			currentSystem: "zh-CN",
			wantLanguage:  "fr",
			wantSystem:    "zh",
			wantChanged:   true,
		},
		{
			name:          "系统语言变化时清除手动语言",
			savedLanguage: "fr",
			savedSystem:   "zh",
			currentSystem: "en-US",
			wantLanguage:  "",
			wantSystem:    "en",
			wantChanged:   true,
		},
		{
			name:          "系统语言未变化时保持配置",
			savedLanguage: "en",
			savedSystem:   "zh-CN",
			currentSystem: "zh-TW",
			wantLanguage:  "en",
			wantSystem:    "zh-CN",
			wantChanged:   false,
		},
		{
			name:          "无法检测系统语言时不修改配置",
			savedLanguage: "ru",
			savedSystem:   "zh",
			currentSystem: "",
			wantLanguage:  "ru",
			wantSystem:    "zh",
			wantChanged:   false,
		},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			language, system, changed := ReconcileStartupLanguage(tc.savedLanguage, tc.savedSystem, tc.currentSystem)
			if language != tc.wantLanguage || system != tc.wantSystem || changed != tc.wantChanged {
				t.Fatalf("ReconcileStartupLanguage()=(%q,%q,%v)，期望 (%q,%q,%v)",
					language, system, changed, tc.wantLanguage, tc.wantSystem, tc.wantChanged)
			}
		})
	}
}

func TestCoreTranslationsHaveNoChineseForLatinAndCyrillicLanguages(t *testing.T) {
	keys := []string{
		"RF4 开源版启动器",
		"RF4 诊断报告", "RF4 诊断工具", "报告已保存", "日志文件：", "配置文件正常", "各项检查正常。",
	}
	for _, lang := range []string{"en", "fr", "ru", "pt"} {
		for _, key := range keys {
			got := Text(lang, key)
			if got == key || hasHan(got) {
				t.Errorf("%s translation for %q is missing or still Chinese: %q", lang, key, got)
			}
		}
	}
}

func TestCatalogEntriesAreComplete(t *testing.T) {
	for source, item := range catalog {
		if item.En == "" || item.Fr == "" || item.Ru == "" || item.Pt == "" {
			t.Errorf("catalog entry %q is incomplete: %+v", source, item)
			continue
		}
		for lang, value := range map[string]string{"en": item.En, "fr": item.Fr, "ru": item.Ru, "pt": item.Pt} {
			if hasHan(value) {
				t.Errorf("%s catalog value still contains Han characters: %q", lang, value)
			}
		}
	}
}

func TestRuleTranslationsAreComplete(t *testing.T) {
	for i, rule := range textRules {
		if rule.text.En == "" || rule.text.Fr == "" || rule.text.Ru == "" || rule.text.Pt == "" {
			t.Errorf("rule %d is incomplete: %+v", i, rule.text)
			continue
		}
		for lang, value := range map[string]string{"en": rule.text.En, "fr": rule.text.Fr, "ru": rule.text.Ru, "pt": rule.text.Pt} {
			if hasHan(value) {
				t.Errorf("%s rule %d still contains Han characters: %q", lang, i, value)
			}
		}
	}
}

func TestFormattedText(t *testing.T) {
	if got := Sprintf("en", "阻断性问题 %d 个，待修复项 %d 个", 2, 3); got != "2 blocking issues, 3 items to repair" {
		t.Fatalf("formatted translation=%q", got)
	}
	for _, lang := range []string{"en", "fr", "ru", "pt"} {
		for _, src := range []string{"程序发生异常：test", "已识别虚拟局域网段: 虚拟局域网 (Radmin / 26段)（26.1.2.3）", "无法连接本地服务端 127.0.0.1:443（请确认本机服务端已启动）"} {
			if got := Text(lang, src); got == src || hasHan(got) {
				t.Errorf("%s: %q", lang, got)
			}
		}
	}
}

func hasHan(s string) bool {
	for _, r := range s {
		if unicode.Is(unicode.Han, r) {
			return true
		}
	}
	return strings.ContainsRune(s, '，')
}
