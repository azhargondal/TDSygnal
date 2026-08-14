# TelegramSignalCollector

Minimal .NET 8 proof of concept that connects to Telegram via TDLib using a normal user account.

**This application is read-only.** It authenticates, lists chats, and prints incoming messages to the console. It does not send, delete, or modify any Telegram data.

## Prerequisites

- Windows 10/11 or Windows Server 2019+
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Microsoft Visual C++ Redistributable 2019+](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist) (required by TDLib native library)
- Telegram API credentials from https://my.telegram.org/apps (`api_id` and `api_hash`)

## Configuration

Set your Telegram API credentials as environment variables. **Never hardcode them.**

PowerShell (current session only):

```powershell
$env:TELEGRAM_API_ID = "12345678"
$env:TELEGRAM_API_HASH = "abcdef1234567890abcdef1234567890"
```

PowerShell (persistent for your user, survives reboots):

```powershell
[Environment]::SetEnvironmentVariable("TELEGRAM_API_ID", "12345678", "User")
[Environment]::SetEnvironmentVariable("TELEGRAM_API_HASH", "abcdef1234567890abcdef1234567890", "User")
```

After setting persistent variables, restart your terminal.

## Build and Run

```powershell
dotnet restore
dotnet build
dotnet run
```

## First Login

On first run, TDLib has no session. You will be prompted:

```
Starting Telegram TDLib client...
TDLib initialized.
Configuring TDLib parameters...
Waiting for authorization...
Enter Telegram phone number (e.g. +1234567890): +923001234567
Enter Telegram login code: 12345
Enter Telegram 2FA password: ********
Telegram authorization successful.
User: Your Name
Telegram connection is ready.
```

- **Phone number**: Include country code with `+` prefix.
- **Login code**: Sent to your Telegram app or via SMS.
- **2FA password**: Only prompted if you have two-factor authentication enabled.

## Session Persistence

After the first successful login, TDLib stores its session in:

```
bin/Debug/net8.0/data/tdlib/
```

This directory contains:

- `td.binlog` — encrypted session file (your auth tokens)
- Database files for chats and messages

**On subsequent runs**, the application reconnects automatically without prompting for login — TDLib reuses the stored session.

**IMPORTANT:** Protect this directory. Anyone with access to these files can impersonate your Telegram account. Never commit it to Git (already excluded in `.gitignore`). Never upload it anywhere.

To force a fresh login, delete the `data/tdlib/` directory.

## What It Does

Once authenticated, the application:

1. Prints your display name
2. Lists up to 50 of your chats (name, ID, type)
3. Listens for incoming messages and prints them to the console
4. Runs until you press `Ctrl+C`

Example output:

```
Available chats:

    1. Saved Messages                          ID: 123456789       Type: Private
    2. Crypto Signals VIP                      ID: -1001234567890  Type: Channel
    3. Family Group                            ID: -987654321      Type: Group

Listening for updates... (Press Ctrl+C to exit)

UPDATE
  Chat ID:    -1001234567890
  Chat Title: Crypto Signals VIP
  Message ID: 456789
  Text:       BTC LONG Entry 64500 TP 66000 SL 63000
```

## Troubleshooting

| Problem | Fix |
|---|---|
| `TELEGRAM_API_ID environment variable is not set` | Set the environment variables (see Configuration above) |
| `DllNotFoundException: tdjson` | Install Visual C++ Redistributable 2019+ |
| `PHONE_NUMBER_INVALID` | Use international format with `+` prefix |
| `PHONE_CODE_INVALID` | Re-run the application and enter the new code sent to your device |
| `PASSWORD_HASH_INVALID` | Wrong 2FA password — re-run and try again |
| `API_ID_INVALID` | Check your `api_id` at https://my.telegram.org/apps |
| Empty chat list | Normal on first run — TDLib needs time to sync. Wait and re-run. |
| App hangs on startup | Check network connectivity to Telegram servers |

## Shutdown

Press `Ctrl+C`. The application closes the TDLib client gracefully before exiting.

## Architecture

```
Environment variables (TELEGRAM_API_ID, TELEGRAM_API_HASH)
        |
        v
    Program.cs
        |
        v
    TDLib NuGet package (C# bindings)
        |
        v
    tdjson.dll (native TDLib, via tdlib.native.win-x64 NuGet)
        |
        v
    Telegram MTProto servers
```

No external services, databases, or frameworks. Just a console app talking to Telegram through TDLib.
