package redact

import (
	"regexp"
	"strings"
	"unicode/utf8"
)

const redacted = "[REDACTED]"

var (
	rePEMBlock = regexp.MustCompile(`(?s)-----BEGIN [A-Z0-9 ]*PRIVATE KEY-----.*?-----END [A-Z0-9 ]*PRIVATE KEY-----`)
	reBearer   = regexp.MustCompile(`(?i)\b(Bearer\s+)[A-Za-z0-9._\-+/=]{16,}`)
	reAIza     = regexp.MustCompile(`\bAIza[0-9A-Za-z_\-]{20,}\b`)
	reSK       = regexp.MustCompile(`\bsk-[A-Za-z0-9_\-]{16,}\b`)
	reGHP      = regexp.MustCompile(`\bghp_[A-Za-z0-9]{20,}\b`)
	reGHPat    = regexp.MustCompile(`\bgithub_pat_[A-Za-z0-9_]{20,}\b`)
	reJWT      = regexp.MustCompile(`\beyJ[A-Za-z0-9_\-]{8,}\.eyJ[A-Za-z0-9_\-]{8,}\.[A-Za-z0-9_\-]{8,}\b`)
	reEnvKV    = regexp.MustCompile(`(?im)^(\s*(?:export\s+)?[A-Z0-9_]*(?:API_KEY|SECRET_KEY|ACCESS_KEY|AUTH_TOKEN|PRIVATE_KEY|TOKEN|SECRET|PASSWORD)[A-Z0-9_]*\s*=\s*)(\S[^\r\n]*)`)
)

// Text scrubs common API keys, bearer tokens, JWTs, PEM blocks, and .env secrets.
func Text(input string) string {
	if input == "" {
		return ""
	}
	out := rePEMBlock.ReplaceAllString(input, "[REDACTED_PRIVATE_KEY]")
	out = reBearer.ReplaceAllString(out, "${1}"+redacted)
	out = reAIza.ReplaceAllString(out, redacted)
	out = reSK.ReplaceAllString(out, redacted)
	out = reGHP.ReplaceAllString(out, redacted)
	out = reGHPat.ReplaceAllString(out, redacted)
	out = reJWT.ReplaceAllString(out, redacted)
	out = reEnvKV.ReplaceAllString(out, "${1}"+redacted)
	return out
}

// TruncateUTF8 truncates s to at most maxBytes without splitting a UTF-8 rune,
// appending suffix when truncation occurs.
func TruncateUTF8(s string, maxBytes int, suffix string) string {
	if maxBytes <= 0 {
		return ""
	}
	if len(s) <= maxBytes {
		return s
	}
	if len(suffix) >= maxBytes {
		return truncateBoundary(suffix, maxBytes)
	}
	target := maxBytes - len(suffix)
	return strings.TrimRight(truncateBoundary(s, target), " \t\r\n") + suffix
}

func truncateBoundary(s string, maxBytes int) string {
	if len(s) <= maxBytes {
		return s
	}
	n := maxBytes
	for n > 0 && !utf8.RuneStart(s[n]) {
		n--
	}
	return s[:n]
}
