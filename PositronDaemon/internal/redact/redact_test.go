package redact

import (
	"strings"
	"testing"
	"unicode/utf8"
)

func TestTextRedactsSecrets(t *testing.T) {
	input := strings.Join([]string{
		"Authorization: Bearer super_secret_bearer_token_1234567890",
		"GEMINI_API_KEY=AIzaSyDummyKeyValue1234567890abcdef",
		"openai=sk-proj1234567890abcdefghij",
		"gh=ghp_1234567890abcdefghij1234567890",
		"pat=github_pat_1234567890_abcdefghijklmnopqrst",
		"jwt=eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.dozjgNryP4J3jVmNHl0w5N_XgL0n3I9PlFUP0THsR8U",
		"DB_PASSWORD=my-super-secret-password",
		"export SERVICE_SECRET=very_secret_val",
		"-----BEGIN RSA PRIVATE KEY-----\nMIIEowIBAAKCAQEA\n-----END RSA PRIVATE KEY-----",
		"safe line: hello orbit positron",
	}, "\n")

	out := Text(input)

	forbidden := []string{
		"super_secret_bearer_token_1234567890",
		"AIzaSyDummyKeyValue1234567890abcdef",
		"sk-proj1234567890abcdefghij",
		"ghp_1234567890abcdefghij1234567890",
		"github_pat_1234567890_abcdefghijklmnopqrst",
		"dozjgNryP4J3jVmNHl0w5N_XgL0n3I9PlFUP0THsR8U",
		"my-super-secret-password",
		"very_secret_val",
		"MIIEowIBAAKCAQEA",
	}
	for _, secret := range forbidden {
		if strings.Contains(out, secret) {
			t.Errorf("secret %q leaked in output:\n%s", secret, out)
		}
	}
	if !strings.Contains(out, "safe line: hello orbit positron") {
		t.Errorf("safe content was altered:\n%s", out)
	}
}

func TestTruncateUTF8PreservesValidRunes(t *testing.T) {
	// Multi-byte Romanian & emoji characters
	s := strings.Repeat("ăâîșț🚀", 100)
	const limit = 128
	suffix := "… [truncated]"
	got := TruncateUTF8(s, limit, suffix)

	if len(got) > limit {
		t.Fatalf("len(got)=%d exceeds limit %d", len(got), limit)
	}
	if !utf8.ValidString(got) {
		t.Fatalf("truncated string is not valid UTF-8")
	}
	if !strings.HasSuffix(got, suffix) {
		t.Fatalf("expected suffix %q in %q", suffix, got)
	}
	if unchanged := TruncateUTF8("short text", 64, suffix); unchanged != "short text" {
		t.Fatalf("unexpected change to short string: %q", unchanged)
	}
}
