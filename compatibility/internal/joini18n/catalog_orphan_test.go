package joini18n

import (
	"go/ast"
	"go/parser"
	"go/token"
	"path/filepath"
	"strconv"
	"strings"
	"testing"
)

// A catalog entry must be used by a production translation sink. Restricting
// the scan to translated values avoids keeping keys alive through comments,
// internal errors, or unrelated string fragments.
func TestCatalogHasNoOrphanKeys(t *testing.T) {
	files, err := filepath.Glob(filepath.Join("..", "..", "cmd", "join", "*.go"))
	if err != nil {
		t.Fatal(err)
	}
	fset := token.NewFileSet()
	var parsed []*ast.File
	for _, file := range files {
		if strings.HasSuffix(file, "_test.go") {
			continue
		}
		node, err := parser.ParseFile(fset, file, nil, 0)
		if err != nil {
			t.Fatal(err)
		}
		parsed = append(parsed, node)
	}

	globals := make(map[string]map[string]bool)
	for _, file := range parsed {
		for _, decl := range file.Decls {
			gen, ok := decl.(*ast.GenDecl)
			if !ok || (gen.Tok != token.CONST && gen.Tok != token.VAR) {
				continue
			}
			for _, spec := range gen.Specs {
				values, ok := spec.(*ast.ValueSpec)
				if !ok {
					continue
				}
				for i, name := range values.Names {
					if i < len(values.Values) {
						addStaticStrings(globals, name.Name, values.Values[i], nil)
					}
				}
			}
		}
	}

	used := map[string]bool{
		// textRules performs nested Text lookups for these labels.
		"虚拟局域网 (Radmin / 26段)":               true,
		"虚拟局域网 (Hamachi / 25段)":              true,
		"虚拟局域网 (Tailscale / 蒲公英 / EasyTier)": true,
		"虚拟局域网 (TUN / 虚拟网卡)":                 true,
	}
	addArg := func(call *ast.CallExpr, index int, locals map[string]map[string]bool) {
		if index >= len(call.Args) {
			return
		}
		for _, value := range staticStrings(call.Args[index], locals, globals) {
			used[value] = true
		}
	}
	for _, file := range parsed {
		name := filepath.Base(fset.Position(file.Pos()).Filename)
		for _, decl := range file.Decls {
			fn, ok := decl.(*ast.FuncDecl)
			if !ok || fn.Body == nil {
				continue
			}
			locals := collectLocalStrings(fn.Body)
			ast.Inspect(fn.Body, func(node ast.Node) bool {
				call, ok := node.(*ast.CallExpr)
				if !ok {
					return true
				}
				switch callName(call.Fun) {
				case "joinText", "joinTextf":
					addArg(call, 0, locals)
				case "messageBox":
					addArg(call, 0, locals)
					addArg(call, 1, locals)
				case "joini18n.Text", "joini18n.Sprintf":
					addArg(call, 1, locals)
				case "add":
					if name == "diagnose.go" {
						addArg(call, 1, locals)
					}
				}
				return true
			})
		}
	}

	const known = "RF4 诊断报告"
	if _, ok := catalog[known]; !ok || !used[known] {
		t.Fatalf("缺少诊断报告基准键 %q", known)
	}
	for key := range catalog {
		if !used[key] {
			t.Errorf("未使用的翻译: %q", key)
		}
	}
}

func collectLocalStrings(body ast.Node) map[string]map[string]bool {
	locals := make(map[string]map[string]bool)
	for pass := 0; pass < 2; pass++ {
		ast.Inspect(body, func(node ast.Node) bool {
			switch item := node.(type) {
			case *ast.AssignStmt:
				if len(item.Lhs) != len(item.Rhs) {
					return true
				}
				for i, left := range item.Lhs {
					if ident, ok := left.(*ast.Ident); ok {
						addStaticStrings(locals, ident.Name, item.Rhs[i], locals)
					}
				}
			case *ast.ValueSpec:
				for i, ident := range item.Names {
					if i < len(item.Values) {
						addStaticStrings(locals, ident.Name, item.Values[i], locals)
					}
				}
			}
			return true
		})
	}
	return locals
}

func addStaticStrings(dst map[string]map[string]bool, name string, expr ast.Expr, locals map[string]map[string]bool) {
	values := staticStrings(expr, locals, nil)
	if len(values) == 0 {
		return
	}
	if dst[name] == nil {
		dst[name] = make(map[string]bool)
	}
	for _, value := range values {
		dst[name][value] = true
	}
}

func staticStrings(expr ast.Expr, locals, globals map[string]map[string]bool) []string {
	switch item := expr.(type) {
	case *ast.BasicLit:
		if item.Kind == token.STRING {
			if value, err := strconv.Unquote(item.Value); err == nil {
				return []string{value}
			}
		}
	case *ast.ParenExpr:
		return staticStrings(item.X, locals, globals)
	case *ast.Ident:
		var values []string
		for _, scope := range []map[string]map[string]bool{locals, globals} {
			if scope != nil {
				for value := range scope[item.Name] {
					values = append(values, value)
				}
			}
		}
		return values
	case *ast.BinaryExpr:
		if item.Op != token.ADD {
			return nil
		}
		var values []string
		for _, left := range staticStrings(item.X, locals, globals) {
			for _, right := range staticStrings(item.Y, locals, globals) {
				values = append(values, left+right)
			}
		}
		return values
	}
	return nil
}

func callName(expr ast.Expr) string {
	switch item := expr.(type) {
	case *ast.Ident:
		return item.Name
	case *ast.SelectorExpr:
		if owner, ok := item.X.(*ast.Ident); ok {
			return owner.Name + "." + item.Sel.Name
		}
		return item.Sel.Name
	}
	return ""
}

func TestCatalogHasNoStaleWALDeletionText(t *testing.T) {
	for source, item := range catalog {
		if !strings.Contains(source, "删掉它们") {
			continue
		}
		t.Errorf("翻译表仍有「删掉它们」这条让用户删 WAL 的旧文案: %q → %+v", source, item)
	}
}
