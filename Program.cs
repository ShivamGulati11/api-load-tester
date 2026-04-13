using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using CsvHelper;
using CsvHelper.Configuration;
using System.Globalization;

const string ApiEndpoint = "https://apigateway.indialends.com/api/gateway/pqkbcreatelead";
const int TotalRequests = 600;
const int DurationSeconds = 60;
const int RequestsPerSecond = TotalRequests / DurationSeconds; // 10 rps
const string CsvFileName = "users.csv";

Console.WriteLine("Starting API Load Test...");

// --- Load CSV ---
if (!File.Exists(CsvFileName))
{
    Console.Error.WriteLine($"Error: CSV file '{CsvFileName}' not found. Please create it with MobileNumber,GUserId columns.");
    Environment.Exit(1);
}

List<UserRecord> users;
try
{
    var csvConfig = new CsvConfiguration(CultureInfo.InvariantCulture)
    {
        HasHeaderRecord = true,
        TrimOptions = TrimOptions.Trim,
    };

    using var reader = new StreamReader(CsvFileName);
    using var csv = new CsvReader(reader, csvConfig);
    users = csv.GetRecords<UserRecord>().ToList();
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Error reading CSV file: {ex.Message}");
    Environment.Exit(1);
    return;
}

if (users.Count == 0)
{
    Console.Error.WriteLine("Error: CSV file contains no valid records.");
    Environment.Exit(1);
    return;
}

Console.WriteLine($"CSV file loaded: {users.Count} records found");

// Build the list of requests (cycle through users if fewer than TotalRequests)
var requestUsers = new List<UserRecord>(TotalRequests);
for (int i = 0; i < TotalRequests; i++)
{
    requestUsers.Add(users[i % users.Count]);
}

Console.WriteLine($"Target: {TotalRequests} requests in {DurationSeconds} seconds");
Console.WriteLine();

// --- HTTP client setup ---
using var httpClient = new HttpClient
{
    Timeout = TimeSpan.FromSeconds(30)
};
httpClient.DefaultRequestHeaders.Add("ClientType", "il");
httpClient.DefaultRequestHeaders.Add("rolevalue", "ilweb");

// --- Counters ---
int completed = 0;
int succeeded = 0;
int failed = 0;
var errors = new ConcurrentBag<string>();

var stopwatch = Stopwatch.StartNew();

// Progress reporter task (prints every 10 seconds)
using var progressCts = new CancellationTokenSource();
var progressTask = Task.Run(async () =>
{
    int lastReported = -1;
    while (!progressCts.Token.IsCancellationRequested)
    {
        try { await Task.Delay(10_000, progressCts.Token); }
        catch (OperationCanceledException) { break; }

        int snap = Volatile.Read(ref completed);
        if (snap != lastReported)
        {
            lastReported = snap;
            int s = Volatile.Read(ref succeeded);
            int f = Volatile.Read(ref failed);
            Console.WriteLine($"[{stopwatch.Elapsed.TotalSeconds:F0}s] Progress: {snap}/{TotalRequests} | Success: {s} | Failed: {f}");
        }
    }
});

// --- Launch requests spread evenly across DurationSeconds ---
// Each batch of RequestsPerSecond tasks is delayed so that batch N starts
// at approximately second N, achieving ~10 requests/second.
int batchSize = RequestsPerSecond; // 10 per second
int batches = TotalRequests / batchSize; // 60 batches

var tasks = new List<Task>(TotalRequests);

for (int batch = 0; batch < batches; batch++)
{
    var batchStart = TimeSpan.FromSeconds(batch);

    for (int i = 0; i < batchSize; i++)
    {
        int index = batch * batchSize + i;
        var user = requestUsers[index];

        tasks.Add(Task.Run(async () =>
        {
            // Wait until the target second window for this batch
            var delay = batchStart - stopwatch.Elapsed;
            if (delay > TimeSpan.Zero)
                await Task.Delay(delay);

            bool ok = await SendRequestAsync(httpClient, user, errors);
            if (ok)
                Interlocked.Increment(ref succeeded);
            else
                Interlocked.Increment(ref failed);
            Interlocked.Increment(ref completed);
        }));
    }
}

await Task.WhenAll(tasks);
stopwatch.Stop();

// Stop progress reporter
progressCts.Cancel();
await progressTask;

// Final progress line
Console.WriteLine($"[{stopwatch.Elapsed.TotalSeconds:F0}s] Progress: {completed}/{TotalRequests} | Success: {succeeded} | Failed: {failed}");
Console.WriteLine();

// --- Summary ---
double successRate = completed > 0 ? (double)succeeded / completed * 100.0 : 0.0;
double rps = completed / stopwatch.Elapsed.TotalSeconds;

Console.WriteLine("=== Summary ===");
Console.WriteLine($"Total Requests: {completed}");
Console.WriteLine($"Successful: {succeeded} ({successRate:F2}%)");
Console.WriteLine($"Failed: {failed} ({100.0 - successRate:F2}%)");
Console.WriteLine($"Duration: {stopwatch.Elapsed.TotalSeconds:F1} seconds");
Console.WriteLine($"Requests/second: {rps:F2}");

if (!errors.IsEmpty)
{
    Console.WriteLine();
    Console.WriteLine("=== Sample Errors (up to 5) ===");
    foreach (var err in errors.Take(5))
        Console.WriteLine($"  - {err}");
}

static async Task<bool> SendRequestAsync(HttpClient client, UserRecord user, ConcurrentBag<string> errors)
{
    try
    {
        var payload = new { GUserId = user.GUserId, MobileNumber = user.MobileNumber };
        var json = JsonSerializer.Serialize(payload);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        using var response = await client.PostAsync(ApiEndpoint, content);

        if (response.IsSuccessStatusCode)
            return true;

        errors.Add($"HTTP {(int)response.StatusCode} for {user.MobileNumber}");
        return false;
    }
    catch (TaskCanceledException)
    {
        errors.Add($"Timeout for {user.MobileNumber}");
        return false;
    }
    catch (HttpRequestException ex)
    {
        errors.Add($"Network error for {user.MobileNumber}: {ex.Message}");
        return false;
    }
    catch (Exception ex)
    {
        errors.Add($"Unexpected error for {user.MobileNumber}: {ex.Message}");
        return false;
    }
}

/// <summary>Represents a single row from the users CSV file.</summary>
public class UserRecord
{
    /// <summary>10-digit mobile number of the user.</summary>
    public string MobileNumber { get; set; } = string.Empty;

    /// <summary>GUID identifier of the user, used as GUserId in the API request body.</summary>
    public string GUserId { get; set; } = string.Empty;
}
