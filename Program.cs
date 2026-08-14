using System.Threading.Channels;
using TdLib;
using TdLib.Bindings;

var apiIdStr = Environment.GetEnvironmentVariable("TELEGRAM_API_ID");
var apiHash = Environment.GetEnvironmentVariable("TELEGRAM_API_HASH");

if (string.IsNullOrWhiteSpace(apiIdStr) || !int.TryParse(apiIdStr, out var apiId))
{
    Console.Error.WriteLine("ERROR: TELEGRAM_API_ID environment variable is not set or not a valid integer.");
    Console.Error.WriteLine("  PowerShell:  $env:TELEGRAM_API_ID = \"your_api_id\"");
    return 1;
}

if (string.IsNullOrWhiteSpace(apiHash))
{
    Console.Error.WriteLine("ERROR: TELEGRAM_API_HASH environment variable is not set.");
    Console.Error.WriteLine("  PowerShell:  $env:TELEGRAM_API_HASH = \"your_api_hash\"");
    return 1;
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

Console.WriteLine("Starting Telegram TDLib client...");

var dbPath = Path.Combine(AppContext.BaseDirectory, "data", "tdlib");
Directory.CreateDirectory(dbPath);

using var client = new TdClient();
client.Bindings.SetLogVerbosityLevel(TdLogLevel.Fatal);

var authChannel = Channel.CreateUnbounded<TdApi.AuthorizationState>();
var isAuthorized = false;

client.UpdateReceived += (_, update) =>
{
    switch (update)
    {
        case TdApi.Update.UpdateAuthorizationState { AuthorizationState: var state }:
            if (!isAuthorized)
            {
                authChannel.Writer.TryWrite(state);
            }
            else if (state is TdApi.AuthorizationState.AuthorizationStateClosed)
            {
                Console.WriteLine("Telegram session closed unexpectedly.");
                cts.Cancel();
            }
            break;

        case TdApi.Update.UpdateNewMessage { Message: var message } when isAuthorized:
            PrintMessage(client, message);
            break;
    }
};

Console.WriteLine("TDLib initialized.");

// Authorization state machine — each state is handled sequentially on the main thread
try
{
    await foreach (var state in authChannel.Reader.ReadAllAsync(cts.Token))
    {
        switch (state)
        {
            case TdApi.AuthorizationState.AuthorizationStateWaitTdlibParameters:
                Console.WriteLine("Configuring TDLib parameters...");
                await client.ExecuteAsync(new TdApi.SetTdlibParameters
                {
                    ApiId = apiId,
                    ApiHash = apiHash,
                    DeviceModel = "Windows Server",
                    SystemLanguageCode = "en",
                    ApplicationVersion = "1.0.0",
                    DatabaseDirectory = dbPath,
                    FilesDirectory = dbPath,
                    UseMessageDatabase = true,
                    UseSecretChats = false,
                    SystemVersion = Environment.OSVersion.VersionString,
                });
                break;

            case TdApi.AuthorizationState.AuthorizationStateWaitPhoneNumber:
                Console.WriteLine("Waiting for authorization...");
                Console.Write("Enter Telegram phone number (e.g. +1234567890): ");
                var phone = Console.ReadLine()?.Trim();
                if (string.IsNullOrEmpty(phone))
                {
                    Console.Error.WriteLine("ERROR: Phone number is required.");
                    return 1;
                }
                await client.ExecuteAsync(new TdApi.SetAuthenticationPhoneNumber
                {
                    PhoneNumber = phone,
                });
                break;

            case TdApi.AuthorizationState.AuthorizationStateWaitCode:
                Console.Write("Enter Telegram login code: ");
                var code = Console.ReadLine()?.Trim();
                if (string.IsNullOrEmpty(code))
                {
                    Console.Error.WriteLine("ERROR: Login code is required.");
                    return 1;
                }
                await client.ExecuteAsync(new TdApi.CheckAuthenticationCode
                {
                    Code = code,
                });
                break;

            case TdApi.AuthorizationState.AuthorizationStateWaitPassword:
                Console.Write("Enter Telegram 2FA password: ");
                var password = Console.ReadLine()?.Trim();
                if (string.IsNullOrEmpty(password))
                {
                    Console.Error.WriteLine("ERROR: 2FA password is required.");
                    return 1;
                }
                await client.ExecuteAsync(new TdApi.CheckAuthenticationPassword
                {
                    Password = password,
                });
                break;

            case TdApi.AuthorizationState.AuthorizationStateReady:
                isAuthorized = true;
                break;

            case TdApi.AuthorizationState.AuthorizationStateClosed:
                Console.Error.WriteLine("ERROR: Telegram session was closed during authorization.");
                return 1;
        }

        if (isAuthorized) break;
    }
}
catch (TdException ex)
{
    Console.Error.WriteLine($"ERROR: TDLib error during authorization: {ex.Message}");
    return 1;
}
catch (OperationCanceledException)
{
    Console.WriteLine("Authorization cancelled.");
    return 1;
}

Console.WriteLine("Telegram authorization successful.");

var me = await client.ExecuteAsync(new TdApi.GetMe());
Console.WriteLine($"User: {me.FirstName} {me.LastName}".TrimEnd());
Console.WriteLine("Telegram connection is ready.");
Console.WriteLine();

await ListChats(client);

Console.WriteLine();
Console.WriteLine("Listening for updates... (Press Ctrl+C to exit)");
Console.WriteLine();

try
{
    await Task.Delay(Timeout.Infinite, cts.Token);
}
catch (OperationCanceledException)
{
}

Console.WriteLine();
Console.WriteLine("Shutting down...");

try
{
    await client.ExecuteAsync(new TdApi.Close());
}
catch
{
}

Console.WriteLine("TDLib closed cleanly.");
return 0;

// ---------------------------------------------------------------------------

static async Task ListChats(TdClient client)
{
    Console.WriteLine("Available chats:");
    Console.WriteLine();

    try
    {
        var chats = await client.ExecuteAsync(new TdApi.GetChats { Limit = 50 });
        var index = 1;

        foreach (var chatId in chats.ChatIds)
        {
            var chat = await client.ExecuteAsync(new TdApi.GetChat { ChatId = chatId });
            var chatType = chat.Type switch
            {
                TdApi.ChatType.ChatTypePrivate => "Private",
                TdApi.ChatType.ChatTypeBasicGroup => "Group",
                TdApi.ChatType.ChatTypeSupergroup sg => sg.IsChannel ? "Channel" : "Supergroup",
                TdApi.ChatType.ChatTypeSecret => "Secret",
                _ => "Unknown",
            };
            Console.WriteLine($"  {index,3}. {chat.Title,-40} ID: {chat.Id,-15} Type: {chatType}");
            index++;
        }

        if (chats.ChatIds.Length == 0)
            Console.WriteLine("  (no chats loaded yet)");
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Error retrieving chats: {ex.Message}");
    }
}

static async void PrintMessage(TdClient client, TdApi.Message message)
{
    try
    {
        var chat = await client.ExecuteAsync(new TdApi.GetChat { ChatId = message.ChatId });
        var text = message.Content switch
        {
            TdApi.MessageContent.MessageText t => t.Text?.Text ?? "",
            _ => $"[{message.Content.GetType().Name.Replace("Message", "")}]",
        };

        if (string.IsNullOrWhiteSpace(text)) return;

        var preview = text.Length > 200 ? text[..200] + "..." : text;
        preview = preview.ReplaceLineEndings(" ");

        Console.WriteLine("UPDATE");
        Console.WriteLine($"  Chat ID:    {message.ChatId}");
        Console.WriteLine($"  Chat Title: {chat.Title}");
        Console.WriteLine($"  Message ID: {message.Id}");
        Console.WriteLine($"  Text:       {preview}");
        Console.WriteLine();
    }
    catch
    {
    }
}
