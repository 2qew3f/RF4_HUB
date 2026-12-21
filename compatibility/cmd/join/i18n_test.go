//go:build windows

package main

import (
	"encoding/json"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func TestParseLanguageOverride(t *testing.T) {
	for _, tc := range []struct {
		args []string
		want string
	}{
		{[]string{"--lang", "en"}, "en"},
		{[]string{"--lang=fr"}, "fr"},
		{[]string{"--server", "127.0.0.1:443", "--lang", "ru"}, "ru"},
		{[]string{"--lang"}, ""},
	} {
		if got := scanLanguageArg(tc.args); got != tc.want {
			t.Fatalf("scanLanguageArg(%v)=%q, want %q", tc.args, got, tc.want)
		}
	}
}

func TestConfigPersistsLanguage(t *testing.T) {
	dir := t.TempDir()
	path := filepath.Join(dir, "join.json")
	cfg := config{Cert: "server.crt", Region: "CN", Language: "ru"}
	if err := saveConfigAt(path, cfg, dir); err != nil {
		t.Fatal(err)
	}
	loaded, _ := loadConfigAt(path, dir)
	if loaded.Language != "ru" {
		t.Fatalf("loaded language=%q, want ru", loaded.Language)
	}
}

func TestStartupLanguageMigrationPersistsAcrossSystemChanges(t *testing.T) {
	dir := t.TempDir()
	path := filepath.Join(dir, "join.json")
	cfg := config{Cert: "server.crt", Region: "CN", Language: "fr"}
	if err := saveConfigAt(path, cfg, dir); err != nil {
		t.Fatal(err)
	}

	loaded, _ := loadConfigAt(path, dir)
	if !reconcileStartupLanguage(&loaded, "zh-CN") {
		t.Fatal("旧配置初始化 system_language 时应标记为已修改")
	}
	if loaded.Language != "fr" || loaded.SystemLanguage != "zh" {
		t.Fatalf("初始化系统基准后配置错误: language=%q system=%q", loaded.Language, loaded.SystemLanguage)
	}
	if err := saveConfigAt(path, loaded, dir); err != nil {
		t.Fatal(err)
	}

	reloaded, _ := loadConfigAt(path, dir)
	if reloaded.Language != "fr" || reloaded.SystemLanguage != "zh" {
		t.Fatalf("初始化结果未落盘: language=%q system=%q", reloaded.Language, reloaded.SystemLanguage)
	}
	if !reconcileStartupLanguage(&reloaded, "en-US") {
		t.Fatal("系统语言变化时应标记为已修改")
	}
	if reloaded.Language != "" || reloaded.SystemLanguage != "en" {
		t.Fatalf("系统语言变化后配置错误: language=%q system=%q", reloaded.Language, reloaded.SystemLanguage)
	}
	if err := saveConfigAt(path, reloaded, dir); err != nil {
		t.Fatal(err)
	}
	final, _ := loadConfigAt(path, dir)
	if final.Language != "" || final.SystemLanguage != "en" {
		t.Fatalf("系统语言变化结果未落盘: language=%q system=%q", final.Language, final.SystemLanguage)
	}
}

func mockWindowsLanguageForTest(t *testing.T, preferred string, langID uint16, localeName string) {
	t.Helper()
	oldPref := detectWindowsPreferredUILangFn
	oldID := detectWindowsDefaultUILangIDFn
	oldLocale := detectWindowsDefaultLocaleNameFn
	t.Cleanup(func() {
		detectWindowsPreferredUILangFn = oldPref
		detectWindowsDefaultUILangIDFn = oldID
		detectWindowsDefaultLocaleNameFn = oldLocale
	})
	detectWindowsPreferredUILangFn = func() string { return preferred }
	detectWindowsDefaultUILangIDFn = func() uint16 { return langID }
	detectWindowsDefaultLocaleNameFn = func() string { return localeName }
}

func TestSystemJoinLanguageDetectsWindowsLanguageAndDefaultsToZH(t *testing.T) {
	t.Setenv("LC_ALL", "")
	t.Setenv("LC_MESSAGES", "")
	t.Setenv("LANG", "en_US.UTF-8")

	// 1) 首选 Windows 显示语言（GetUserPreferredUILanguages）
	for _, tc := range []struct {
		tag  string
		want string
	}{
		{"en-US", "en"},
		{"ru-RU", "ru"},
		{"ja-JP", "zh"},
		{"fr-FR", "fr"},
		{"pt-BR", "pt"},
		{"zh-CN", "zh"},
		{"zh-TW", "zh"},
		// 未匹配到的系统语言必须回退到中文，不能被 LANG 环境变量带偏。
		{"de-DE", "zh"},
		{"ko-KR", "zh"},
	} {
		mockWindowsLanguageForTest(t, tc.tag, 0, "")
		if got := systemJoinLanguage(); got != tc.want {
			t.Fatalf("preferred=%q -> systemJoinLanguage()=%q, want %q", tc.tag, got, tc.want)
		}
	}

	// 2) 回退 GetUserDefaultUILanguage LANGID
	for _, tc := range []struct {
		langID uint16
		want   string
	}{
		{0x0409, "en"},
		{0x0419, "ru"},
		{0x0411, "zh"},
		{0x040c, "fr"},
		{0x0416, "pt"},
		{0x0804, "zh"},
		{0x0407, "zh"},
	} {
		mockWindowsLanguageForTest(t, "", tc.langID, "")
		if got := systemJoinLanguage(); got != tc.want {
			t.Fatalf("langID=0x%04x -> systemJoinLanguage()=%q, want %q", tc.langID, got, tc.want)
		}
	}

	// 3) 再回退 GetUserDefaultLocaleName
	mockWindowsLanguageForTest(t, "", 0, "ru-RU")
	if got := systemJoinLanguage(); got != "ru" {
		t.Fatalf("localeName=ru-RU -> systemJoinLanguage()=%q, want ru", got)
	}
	mockWindowsLanguageForTest(t, "", 0, "es-ES")
	if got := systemJoinLanguage(); got != "zh" {
		t.Fatalf("unmatched localeName=es-ES -> systemJoinLanguage()=%q, want zh", got)
	}
}

func TestSystemGameRegionMatchesWindowsLanguageAndDefaultsToCN(t *testing.T) {
	t.Setenv("LC_ALL", "")
	t.Setenv("LC_MESSAGES", "")
	t.Setenv("LANG", "en_US.UTF-8")

	for _, tc := range []struct {
		tag  string
		want string
	}{
		{"zh-CN", "CN"},
		{"zh-TW", "CN"},
		{"en-US", "EN"},
		{"en-GB", "EN"},
		{"ru-RU", "RU"},
		{"fr-FR", "FR"},
		{"ja-JP", "CN"},
		{"de-DE", "DE"},
		{"pl-PL", "PL"},
		{"ko-KR", "KR"},
		{"es-ES", "ES"},
		{"pt-BR", "EN"},
		{"it-IT", "IT"},
		{"ar-SA", "CN"},
		{"sv-SE", "CN"},
	} {
		mockWindowsLanguageForTest(t, tc.tag, 0, "")
		if got := systemGameRegion(); got != tc.want {
			t.Fatalf("preferred=%q -> systemGameRegion()=%q, want %q", tc.tag, got, tc.want)
		}
	}

	// 空 Windows 语言与空环境变量时回退 CN。
	t.Setenv("LANG", "")
	mockWindowsLanguageForTest(t, "", 0, "")
	if got := systemGameRegion(); got != "CN" {
		t.Fatalf("empty system language -> systemGameRegion()=%q, want CN", got)
	}

	// LANGID 回退校验
	for _, tc := range []struct {
		langID uint16
		want   string
	}{
		{0x0409, "EN"},
		{0x0419, "RU"},
		{0x0411, "CN"},
		{0x0407, "DE"},
		{0x0416, "EN"},
		{0x0401, "CN"},
	} {
		mockWindowsLanguageForTest(t, "", tc.langID, "")
		if got := systemGameRegion(); got != tc.want {
			t.Fatalf("langID=0x%04x -> systemGameRegion()=%q, want %q", tc.langID, got, tc.want)
		}
	}
}

func TestPackagedDefaultsAndSaveConfigFollowWindowsRegionWithoutFreezing(t *testing.T) {
	oldRegion := packagedRegion
	t.Cleanup(func() { packagedRegion = oldRegion })
	packagedRegion = ""

	mockWindowsLanguageForTest(t, "ru-RU", 0, "")
	if got := packagedDefaults().Region; got != "RU" {
		t.Fatalf("Windows ru-RU -> packagedDefaults().Region=%q, want RU", got)
	}

	dir := t.TempDir()
	path := filepath.Join(dir, "join.json")
	loaded, _ := loadConfigAt(path, dir)
	if loaded.Region != "RU" || loaded.regionFromLocal || loaded.localRegion != "" {
		t.Fatalf("首次加载区域来源异常: %+v", loaded)
	}
	loaded.GamePath = `D:\Games\RF4\rf4_x64.exe`
	if err := saveConfigAt(path, loaded, dir); err != nil {
		t.Fatal(err)
	}
	rawBytes, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	var rawMap map[string]any
	if err := json.Unmarshal(rawBytes, &rawMap); err != nil {
		t.Fatal(err)
	}
	if _, hasRegion := rawMap["region"]; hasRegion {
		t.Fatalf("未显式设置 region 时不应固化进 join.json: %s", string(rawBytes))
	}
	if _, hasLang := rawMap["language"]; hasLang {
		t.Fatalf("未手动切换语言时不应固化进 join.json: %s", string(rawBytes))
	}

	// 系统语言切换为英文或未匹配语言后，再次加载应实时跟随。
	mockWindowsLanguageForTest(t, "en-US", 0, "")
	if reloaded, _ := loadConfigAt(path, dir); reloaded.Region != "EN" {
		t.Fatalf("切换 Windows 语言到 en-US 后未实时跟随: got=%q want=EN", reloaded.Region)
	}
	mockWindowsLanguageForTest(t, "sv-SE", 0, "")
	if reloaded, _ := loadConfigAt(path, dir); reloaded.Region != "CN" {
		t.Fatalf("未匹配语言 sv-SE 应默认 CN: got=%q want=CN", reloaded.Region)
	}

	// 显式写入 join.json 的 region 必须被保留，不被系统语言覆盖。
	explicitJSON := `{"cert":"server.crt","game_path":"D:\\Games\\RF4\\rf4_x64.exe","region":"EU"}`
	if err := os.WriteFile(path, []byte(explicitJSON), 0o644); err != nil {
		t.Fatal(err)
	}
	mockWindowsLanguageForTest(t, "en-US", 0, "")
	explicitCfg, _ := loadConfigAt(path, dir)
	if explicitCfg.Region != "EU" || !explicitCfg.regionFromLocal {
		t.Fatalf("显式本地 region 未生效: %+v", explicitCfg)
	}
	if err := saveConfigAt(path, explicitCfg, dir); err != nil {
		t.Fatal(err)
	}
	if b, _ := os.ReadFile(path); !strings.Contains(string(b), `"region": "EU"`) {
		t.Fatalf("显式本地 region 在保存后丢失: %s", string(b))
	}

	// 显式构建期 packagedRegion 优先于系统语言。
	packagedRegion = "US"
	if got := packagedDefaults().Region; got != "US" {
		t.Fatalf("显式 packagedRegion=US 应覆盖系统语言: got=%q", got)
	}
}
