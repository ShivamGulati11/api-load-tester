# API Load Tester

A C# console application that performs load testing by sending 600 HTTP POST requests to an API endpoint within 1 minute (10 requests/second).

## Requirements

- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) or later

## Project Structure

```
api-load-tester/
├── ApiLoadTester.csproj   # Project file
├── Program.cs             # Main application logic
├── users.csv              # Sample input data (620 records)
├── .gitignore
└── README.md
```

## CSV File Format

The application reads user data from `users.csv` in the same directory as the executable.

```
MobileNumber,GUserId
9630764059,6232ED6F-DABC-430C-A368-2810A2BED71B
9876543210,A1B2C3D4-E5F6-4A5B-8C9D-0E1F2A3B4C5D
```

- **MobileNumber** – 10-digit mobile number
- **GUserId** – GUID string

If the CSV has fewer than 600 rows the entries are cycled to reach the 600-request target.

## Setup & Usage

### 1. Clone the repository

```bash
git clone https://github.com/ShivamGulati11/api-load-tester.git
cd api-load-tester
```

### 2. Add your CSV data

Replace `users.csv` with your own data file, or use the sample file included in the repository.

### 3. Build the application

```bash
dotnet build
```

### 4. Run the load test

```bash
dotnet run
```

Or run the compiled binary directly (copy `users.csv` next to it):

```bash
dotnet publish -c Release -o ./publish
cp users.csv ./publish/
./publish/ApiLoadTester
```

## Example Output

```
Starting API Load Test...
CSV file loaded: 620 records found
Target: 600 requests in 60 seconds

[10s] Progress: 100/600 | Success: 98 | Failed: 2
[20s] Progress: 200/600 | Success: 195 | Failed: 5
[30s] Progress: 300/600 | Success: 292 | Failed: 8
[40s] Progress: 400/600 | Success: 390 | Failed: 10
[50s] Progress: 500/600 | Success: 487 | Failed: 13
[60s] Progress: 600/600 | Success: 584 | Failed: 16

=== Summary ===
Total Requests: 600
Successful: 584 (97.33%)
Failed: 16 (2.67%)
Duration: 60.2 seconds
Requests/second: 9.97
```

## Configuration

The following constants at the top of `Program.cs` can be adjusted:

| Constant | Default | Description |
|---|---|---|
| `TotalRequests` | `600` | Total number of HTTP requests to send |
| `DurationSeconds` | `60` | Target duration window in seconds |
| `CsvFileName` | `users.csv` | Path to the input CSV file |

## API Details

- **Endpoint**: `https://apigateway.indialends.com/api/gateway/pqkbcreatelead`
- **Method**: POST
- **Headers**: `ClientType: il`, `rolevalue: ilweb`, `Content-Type: application/json`
- **Body**:
  ```json
  {
      "GUserId": "<from CSV>",
      "MobileNumber": "<from CSV>"
  }
  ```

## Error Handling

- Missing or malformed CSV: the application prints a descriptive error and exits.
- Network timeouts (>30 s): counted as failures, logged in the summary.
- Non-2xx HTTP responses: counted as failures with the status code logged.
- Up to 5 sample error messages are displayed in the summary.
