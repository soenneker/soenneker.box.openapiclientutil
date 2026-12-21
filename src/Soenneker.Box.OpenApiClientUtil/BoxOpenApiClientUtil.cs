using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Kiota.Http.HttpClientLibrary;
using Soenneker.Extensions.Configuration;
using Soenneker.Extensions.ValueTask;
using Soenneker.Box.HttpClients.Abstract;
using Soenneker.Box.OpenApiClientUtil.Abstract;
using Soenneker.Box.OpenApiClient;
using Soenneker.Kiota.GenericAuthenticationProvider;
using Soenneker.Utils.AsyncSingleton;

namespace Soenneker.Box.OpenApiClientUtil;

/// <inheritdoc cref="IBoxOpenApiClientUtil" />
public sealed class BoxOpenApiClientUtil : IBoxOpenApiClientUtil
{
    private readonly AsyncSingleton<ClientState> _client;

    public BoxOpenApiClientUtil(IBoxOpenApiHttpClient httpClientUtil, IConfiguration configuration)
    {
        _client = new AsyncSingleton<ClientState>((httpClientUtil, configuration), static async (state, token) =>
        {
            var (clientProvider, config) = ((IBoxOpenApiHttpClient, IConfiguration))state;
            HttpClient httpClient = await clientProvider.Get(token).NoSync();

            var apiKey = config.GetStringStrict("Box:ApiKey");
            string authHeaderName = config["Box:AuthHeaderName"] ?? "Authorization";
            string? template = config["Box:AuthHeaderValueTemplate"];
            string authHeaderValue = template is null ? "Bearer " + apiKey : template.Replace("{token}", apiKey, StringComparison.Ordinal);

            var requestAdapter = new HttpClientRequestAdapter(
                new GenericAuthenticationProvider(headerName: authHeaderName, headerValue: authHeaderValue),
                httpClient: httpClient);

            return new ClientState(new BoxOpenApiClient(requestAdapter), requestAdapter);
        });
    }

    public ValueTask<BoxOpenApiClient> Get(CancellationToken cancellationToken = default)
    {
        ValueTask<ClientState> pending;
        try
        {
            pending = _client.Get(cancellationToken);
        }
        catch (ObjectDisposedException ex)
        {
            return ValueTask.FromException<BoxOpenApiClient>(ex);
        }

        return pending.IsCompletedSuccessfully
            ? new ValueTask<BoxOpenApiClient>(pending.Result.Client)
            : AwaitClient(pending);

        static async ValueTask<BoxOpenApiClient> AwaitClient(ValueTask<ClientState> task) =>
            (await task.NoSync()).Client;
    }

    public void Dispose()
    {
        _client.Dispose();
    }

    public ValueTask DisposeAsync()
    {
        return _client.DisposeAsync();
    }

    private sealed class ClientState : IDisposable
    {
        private readonly HttpClientRequestAdapter _requestAdapter;

        public BoxOpenApiClient Client { get; }

        public ClientState(BoxOpenApiClient client, HttpClientRequestAdapter requestAdapter)
        {
            Client = client;
            _requestAdapter = requestAdapter;
        }

        public void Dispose()
        {
            _requestAdapter.Dispose();
        }
    }
}
