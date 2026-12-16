using System.Net;
using System.Text;
using GameHub.Core.Domain;
using GameHub.Infrastructure.News;
using Xunit;

namespace GameHub.Tests;

public sealed class SteamNewsProviderTests
{
    [Fact]
    public async Task GetLatestAsync_ParsesNewsAndStripsMarkup()
    {
        const string payload = """
        {
          "appnews": {
            "newsitems": [
              {
                "gid": "article-1",
                "title": "Patch notes",
                "url": "https://store.steampowered.com/news/app/440/view/1",
                "contents": "<p>Hello &amp; welcome</p>",
                "date": 1700000000
              }
            ]
          }
        }
        """;
        using var client = new HttpClient(new StubHandler(payload));
        var provider = new SteamNewsProvider(client);
        var game = new Game("Team Fortress 2");
        game.SetPlatform("steam", "440");

        var result = await provider.GetLatestAsync([game]);

        var article = Assert.Single(result);
        Assert.Equal("Patch notes", article.Title);
        Assert.Equal("Hello & welcome", article.Summary);
        Assert.Equal("Team Fortress 2", article.GameTitle);
        Assert.Equal("https://store.steampowered.com/news/app/440/view/1", article.Url.AbsoluteUri);
    }

    [Fact]
    public async Task GetLatestAsync_IgnoresUnsafeArticleUrls()
    {
        const string payload = """
        {
          "appnews": {
            "newsitems": [
              {
                "gid": "article-1",
                "title": "Unsafe link",
                "url": "javascript:alert(1)",
                "contents": "No",
                "date": 1700000000
              }
            ]
          }
        }
        """;
        using var client = new HttpClient(new StubHandler(payload));
        var provider = new SteamNewsProvider(client);
        var game = new Game("Example");
        game.SetPlatform("steam", "123");

        var result = await provider.GetLatestAsync([game]);

        Assert.Empty(result);
    }

    private sealed class StubHandler(string payload) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            });
    }
}
