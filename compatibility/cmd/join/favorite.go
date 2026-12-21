//go:build windows

package main

// A Hub login is bound to the locked command-line target.
type favoriteLogin struct {
	Server, Account, Password, World, Key string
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
