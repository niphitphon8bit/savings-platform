using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Savings.IntegrationTests;

/// <summary>Through HTTP, with a real database: routing, JSON, status codes, EF mapping and the migration.</summary>
public class ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly HttpClient _client = factory.CreateClient();

    private record Holding(string Fund, decimal Units, decimal UnitPrice, decimal Value);
    private record Account(Guid Id, string OwnerName, decimal Cash, Holding[] Holdings, decimal TotalValue);
    private record Deposit(Guid Id, decimal Amount);
    private record Order(Guid Id, string Fund, string Side, decimal Units, decimal UnitPrice, decimal CashAmount);
    private record Problem(int Status, string Title, string? Code);

    private async Task<Account> CreateAccountAsync()
    {
        var response = await _client.PostAsJsonAsync("/accounts", new { ownerName = "Somchai" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Account>(Json))!;
    }

    private Task<HttpResponseMessage> PostAsync(string url, object body, string? key = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return _client.SendAsync(request);
    }

    private Task<HttpResponseMessage> DepositAsync(Guid accountId, decimal amount, string? key = null) =>
        PostAsync($"/accounts/{accountId}/deposits", new { amount }, key);

    private async Task<Account> GetAccountAsync(Guid id) =>
        (await _client.GetFromJsonAsync<Account>($"/accounts/{id}", Json))!;

    [Fact]
    public async Task Health_check_reports_healthy()
    {
        var response = await _client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Funds_are_seeded_by_the_migration()
    {
        var funds = await _client.GetFromJsonAsync<JsonElement[]>("/funds");
        Assert.Equal(["BONDS", "GREEN", "WORLD"], funds!.Select(f => f.GetProperty("code").GetString()));
    }

    [Fact]
    public async Task Create_account_returns_201_with_location()
    {
        var response = await _client.PostAsJsonAsync("/accounts", new { ownerName = "Somchai" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var account = await response.Content.ReadFromJsonAsync<Account>(Json);
        Assert.Equal($"/accounts/{account!.Id}", response.Headers.Location!.ToString());
        Assert.Equal(0m, account.Cash);
    }

    [Fact]
    public async Task Create_account_without_name_is_400_problem_details()
    {
        var response = await _client.PostAsJsonAsync("/accounts", new { ownerName = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<Problem>(Json);
        Assert.Equal("owner_name_invalid", problem!.Code);
    }

    [Fact]
    public async Task Unknown_account_is_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/accounts/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DepositAsync(Guid.NewGuid(), 10m)).StatusCode);
    }

    [Fact]
    public async Task Deposit_without_idempotency_key_is_400()
    {
        var account = await CreateAccountAsync();
        var response = await _client.PostAsJsonAsync($"/accounts/{account.Id}/deposits", new { amount = 10m });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Repeating_a_deposit_with_the_same_key_moves_money_once()
    {
        var account = await CreateAccountAsync();

        var first = await DepositAsync(account.Id, 100m, key: "dep-1");
        var retry = await DepositAsync(account.Id, 100.00m, key: "dep-1"); // same amount, written differently

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        var firstBody = await first.Content.ReadFromJsonAsync<Deposit>(Json);
        var retryBody = await retry.Content.ReadFromJsonAsync<Deposit>(Json);
        Assert.Equal(firstBody!.Id, retryBody!.Id);
        Assert.Equal(100m, (await GetAccountAsync(account.Id)).Cash);
    }

    [Fact]
    public async Task Same_key_with_a_different_amount_is_409()
    {
        var account = await CreateAccountAsync();
        await DepositAsync(account.Id, 100m, key: "dep-1");

        var response = await DepositAsync(account.Id, 999m, key: "dep-1");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(100m, (await GetAccountAsync(account.Id)).Cash);
    }

    [Fact]
    public async Task Ten_identical_deposits_at_once_create_one()
    {
        var account = await CreateAccountAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => DepositAsync(account.Id, 50m, key: "same-key")));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(responses, r => Assert.True(r.IsSuccessStatusCode, $"got {(int)r.StatusCode}"));
        Assert.Equal(50m, (await GetAccountAsync(account.Id)).Cash);
    }

    [Fact]
    public async Task Ten_different_deposits_at_once_all_count()
    {
        var account = await CreateAccountAsync();

        // Ten writers on one account: the server retries a few times, then may answer 409 "concurrent_update".
        // A well-behaved client retries with the SAME key, which the idempotency check makes safe.
        async Task<HttpResponseMessage> DepositWithClientRetry()
        {
            var key = Guid.NewGuid().ToString();
            for (var attempt = 1; ; attempt++)
            {
                var response = await DepositAsync(account.Id, 10m, key);
                if (response.StatusCode != HttpStatusCode.Conflict || attempt == 5) return response;
                Assert.Equal("concurrent_update", (await response.Content.ReadFromJsonAsync<Problem>(Json))!.Code);
            }
        }

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => DepositWithClientRetry()));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        Assert.Equal(100m, (await GetAccountAsync(account.Id)).Cash);
    }

    [Fact]
    public async Task Buy_then_sell_updates_cash_and_holdings()
    {
        var account = await CreateAccountAsync();
        await DepositAsync(account.Id, 1000m);

        var buy = await PostAsync($"/accounts/{account.Id}/orders", new { fund = "world", side = "buy", amount = 250.80m });
        Assert.Equal(HttpStatusCode.Created, buy.StatusCode);
        var bought = await buy.Content.ReadFromJsonAsync<Order>(Json);
        Assert.Equal(("WORLD", "buy", 2m, 250.80m), (bought!.Fund, bought.Side, bought.Units, bought.CashAmount));

        var sell = await PostAsync($"/accounts/{account.Id}/orders", new { fund = "WORLD", side = "sell", units = 0.5m });
        Assert.Equal(HttpStatusCode.Created, sell.StatusCode);

        var after = await GetAccountAsync(account.Id);
        Assert.Equal(811.90m, after.Cash); // 1000 - 250.80 + 62.70
        var holding = Assert.Single(after.Holdings);
        Assert.Equal(("WORLD", 1.5m, 188.10m), (holding.Fund, holding.Units, holding.Value));
        Assert.Equal(1000.00m, after.TotalValue);

        var history = await _client.GetFromJsonAsync<Order[]>($"/accounts/{account.Id}/orders", Json);
        Assert.Equal(2, history!.Length);
    }

    [Fact]
    public async Task Buying_with_too_little_cash_is_422_and_changes_nothing()
    {
        var account = await CreateAccountAsync();
        await DepositAsync(account.Id, 100m);

        var response = await PostAsync($"/accounts/{account.Id}/orders", new { fund = "WORLD", side = "buy", amount = 100.01m });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("insufficient_cash", (await response.Content.ReadFromJsonAsync<Problem>(Json))!.Code);
        var after = await GetAccountAsync(account.Id);
        Assert.Equal(100m, after.Cash);
        Assert.Empty(after.Holdings);
    }

    [Theory]
    [InlineData("""{ "fund": "WORLD", "side": "hold", "amount": 10 }""")]
    [InlineData("""{ "fund": "WORLD", "side": "buy" }""")]
    [InlineData("""{ "fund": "WORLD", "side": "sell", "amount": 10 }""")]
    [InlineData("""{ "fund": "NOPE", "side": "buy", "amount": 10 }""")]
    [InlineData("""{ "fund": "WORLD", "side": "buy", "amount": 10.001 }""")]
    public async Task Invalid_orders_are_400(string json)
    {
        var account = await CreateAccountAsync();
        await DepositAsync(account.Id, 100m);

        var request = new HttpRequestMessage(HttpMethod.Post, $"/accounts/{account.Id}/orders")
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
