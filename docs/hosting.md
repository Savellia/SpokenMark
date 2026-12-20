# Self-hosting the read-only connector

The desktop relay assistant is optional. This terminal-based alternative uses the same local authorization and selection checks. It requires a domain, an HTTPS reverse proxy that you operate, and an available PC. The software does not require an additional subscription. Connectivity and hosting costs depend on your setup.

1. Choose a dedicated HTTPS origin without a path or a custom port. Serve it from a reverse proxy on the same PC. Forward all paths to **127.0.0.1:8787**. Overwrite Host with the chosen public hostname and X-Forwarded-Proto with https. Strip incoming forwarding headers first. Preserve Origin, Authorization and WWW-Authenticate. Disable request and response logging, URL query logging, caching and redirects. Keep the loopback port private.
2. Review **Recherche → Accès MCP**. This mode exposes **every completed transcript, including future ones, except excluded meetings**. Use the desktop manual mode for a narrower selection. Stop the desktop relay separately if you want to use this as your only endpoint.
3. In an interactive terminal in the installation directory, run the following command using your own hostname.

```powershell
.\MCP\Remote\node.exe .\MCP\Remote\selfhost.cjs --all-completed https://meetings.example.org
```

4. Add the HTTPS URL with the **/mcp** path to a supported client. Press Enter in the local terminal to show the current pairing code. Enter it only on your own login page and confirm the client identity. Stop with Ctrl+C. A restart requires pairing again. The terminal does not register a service or save authorizations.

The proxy and client are trusted parties. Only the local machine processes the original recordings. The proxy sees OAuth traffic, queries and returned text. Use a valid TLS certificate, restrict proxy administration, enforce body size and request limits, and keep the software patched. Test discovery and rejection of unauthenticated requests using synthetic data before using real meetings.
