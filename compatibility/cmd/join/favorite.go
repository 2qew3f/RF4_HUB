//go:build windows

package main

import (
	"encoding/json"
	"io"
	"os"
	"strings"
)

// A Hub login is bound to the locked command-line target. Do not put its
// password in editable fields, config files, process arguments or the log.
type favoriteLogin struct {
	Server, Account, Password, World, Key string
}

func readFavorite(r io.Reader, surface, world string, cli runtimeOverrides) favoriteLogin {
	data, err := io.ReadAll(io.LimitReader(r, 8193))
	defer clear(data)
	var f favoriteLogin
	if err != nil || len(data) > 8192 || json.Unmarshal(data, &f) != nil ||
		cli.Server == "" || f.Server != cli.Server || f.Account == "" ||
		strings.TrimSpace(f.Account) != f.Account || len([]rune(f.Account)) > 128 || len([]rune(f.Password)) > 256 {
		return favoriteLogin{}
	}
	if surface == "hub" && world != "" && world == f.World && f.Server == "127.0.0.1:443" && f.Key == "" {
		return f
	}
	if surface == "lan" && f.World == "" && f.Key == cli.ConfigKey && (f.Key != "" || f.Password == "") {
		host, _, err := parseServerOverride(f.Server)
		if err == nil && !isLoopbackHost(host) && validateLocalOrLANHost(host) == nil {
			return f
		}
	}
	return favoriteLogin{}
}

func takeFavorite(cli runtimeOverrides) favoriteLogin {
	if !managedJoin() || os.Getenv("RF4_HUB_LOGIN_PIPE") != "1" || os.Stdin == nil {
		return favoriteLogin{}
	}
	_ = os.Unsetenv("RF4_HUB_LOGIN_PIPE")
	defer os.Stdin.Close()
	return readFavorite(os.Stdin, os.Getenv("RF4_HUB_SURFACE"), os.Getenv("RF4_HUB_WORLD_ID"), cli)
}

func (d *joinDialog) favoriteReady() bool {
	f := d.favorite
	return f.Password != "" && d.roomTicket == "" && d.serverLocked && !d.identityEdited &&
		f.Server == d.fields[targetServer].value() && f.Account == d.fields[targetAccount].value() &&
		d.fields[targetPassword].value() == ""
}

func (f favoriteLogin) accepts(res runtimeConfig) bool {
	// Even on loopback the gateway supplies the signed leaf. Only the key
	// comes from the local world. A static or cached leaf is not enough.
	if res.Sources.Cert != sourceRemote || len(res.Config.certPEM) == 0 ||
		canonicalServer(res.Config.Host, res.Config.Port) != f.Server {
		return false
	}
	if f.World != "" {
		return res.Sources.Key == sourceLocal
	}
	return f.Key != "" && res.Sources.Key == sourceCLI
}
