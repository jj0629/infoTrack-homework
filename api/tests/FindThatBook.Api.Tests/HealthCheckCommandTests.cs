using System.Net;
using FindThatBook.Api.Setup;

namespace FindThatBook.Api.Tests;

public sealed class HealthCheckCommandTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private static readonly Uri Url = new("http://localhost:8080/health");

    private sealed class Answer(Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond());
    }

    [Fact]
    public async Task Healthy_is_exit_code_0() =>
        Assert.Equal(0, await HealthCheckCommand.RunAsync(new HttpClient(new Answer(() => new(HttpStatusCode.OK))), Url, _ct));

    [Fact]
    public async Task Unhealthy_is_exit_code_1() =>
        Assert.Equal(1, await HealthCheckCommand.RunAsync(new HttpClient(new Answer(() => new(HttpStatusCode.ServiceUnavailable))), Url, _ct));

    [Fact]
    public async Task Not_listening_is_exit_code_1() =>
        Assert.Equal(1, await HealthCheckCommand.RunAsync(new HttpClient(new Answer(() => throw new HttpRequestException("refused"))), Url, _ct));
}
