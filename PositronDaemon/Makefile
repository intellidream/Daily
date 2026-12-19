BINARY := positron-daemon
WIN_ARM64_BINARY := positron-daemon-win-arm64.exe
BIN_DIR := bin

.PHONY: build build-windows-arm64 test clean

build:
	@mkdir -p $(BIN_DIR)
	go build -trimpath -o $(BIN_DIR)/$(BINARY) ./cmd/positron-daemon

build-windows-arm64:
	@mkdir -p $(BIN_DIR)
	GOOS=windows GOARCH=arm64 CGO_ENABLED=0 go build -trimpath -o $(BIN_DIR)/$(WIN_ARM64_BINARY) ./cmd/positron-daemon

test:
	go test -v -race ./...

clean:
	rm -rf $(BIN_DIR)
