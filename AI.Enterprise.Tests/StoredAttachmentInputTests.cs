using System.Net;
using System.Text;
using System.Text.Json;
using AI.Enterprise.Agents;
using Microsoft.Extensions.AI;
using OpenAI;
using OpenAI.Responses;
using System.ClientModel;
using System.ClientModel.Primitives;

namespace AI.Enterprise.Tests;

// These integration tests exercise the pinned SDK's preview Responses API over in-memory HTTP.
#pragma warning disable OPENAI001
public sealed class StoredAttachmentInputTests
{
    [Fact]
    public async Task AlreadyStoredAttachmentMessageProducesExplicitEmptyInputWithoutAnotherUserItem()
    {
        using var fixture = new ResponsesFixture();
        await fixture.CaptureAsync([]);
        var request = Assert.Single(fixture.Handler.Requests);
        Assert.True(request.TryGetProperty("input", out var input));
        Assert.Equal(JsonValueKind.Array, input.ValueKind);
        Assert.Equal(0, input.GetArrayLength());
        var conversation = request.GetProperty("conversation");
        Assert.Equal("conv_stored_attachments", conversation.ValueKind == JsonValueKind.String ? conversation.GetString() : conversation.GetProperty("id").GetString());
        Assert.True(request.GetProperty("stream").GetBoolean());
    }

    [Fact]
    public async Task StoredInputOptionsDoNotEraseToolResultsOrAccumulateInputBetweenRequests()
    {
        using var fixture = new ResponsesFixture();
        await fixture.CaptureAsync([]);
        await fixture.CaptureAsync([new ChatMessage(ChatRole.Tool, [new FunctionResultContent("call-1", "tool output")])]);
        await fixture.CaptureAsync([new ChatMessage(ChatRole.User, "A new question")]);
        var requests = fixture.Handler.Requests.ToArray();
        Assert.Equal(3, requests.Length);
        Assert.Equal(0, requests[0].GetProperty("input").GetArrayLength());
        var toolInput = requests[1].GetProperty("input");
        Assert.Equal(1, toolInput.GetArrayLength());
        Assert.Equal("function_call_output", toolInput[0].GetProperty("type").GetString());
        Assert.Equal("call-1", toolInput[0].GetProperty("call_id").GetString());
        Assert.Contains("tool output", toolInput[0].GetProperty("output").GetString()!);
        var textInput = requests[2].GetProperty("input");
        Assert.Equal(1, textInput.GetArrayLength());
        Assert.Equal("user", textInput[0].GetProperty("role").GetString());
        Assert.Contains("A new question", textInput.GetRawText());
        Assert.DoesNotContain("call-1", textInput.GetRawText());
    }

    private sealed class ResponsesFixture : IDisposable
    {
        public CaptureHandler Handler { get; } = new();
        private readonly HttpClient http;
        private readonly IChatClient client;
        private readonly ChatOptions options;

        public ResponsesFixture()
        {
            http = new(Handler);
            client = new ResponsesClient(new ApiKeyCredential("fixture-key"), new OpenAIClientOptions
            {
                Endpoint = new Uri("https://responses.example.test"),
                Transport = new HttpClientPipelineTransport(http),
                RetryPolicy = new ClientRetryPolicy(0)
            }).AsIChatClient("fixture-model");
            options = AgentRunner.CreateStoredMessageRunOptions("fixture-model").ChatOptions!;
            options.ConversationId = "conv_stored_attachments";
        }

        public async Task CaptureAsync(IReadOnlyList<ChatMessage> messages)
        {
            // Return a deliberate fixture HTTP 400 after capturing serialization; no model is invoked.
            await Assert.ThrowsAsync<ClientResultException>(async () =>
            {
                await foreach (var _ in client.GetStreamingResponseAsync(messages, options, TestContext.Current.CancellationToken)) { }
            });
        }

        public void Dispose()
        {
            client.Dispose();
            http.Dispose();
        }
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        public List<JsonElement> Requests { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("responses.example.test", request.RequestUri!.Host);
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            Requests.Add(json.RootElement.Clone());
            return new(HttpStatusCode.BadRequest)
            {
                Content = new StringContent("""{"error":{"message":"Request captured by fixture.","type":"invalid_request_error","code":"fixture_capture"}}""",
                    Encoding.UTF8, "application/json")
            };
        }
    }
}
#pragma warning restore OPENAI001
