using System.Text.Json.Serialization;

namespace Skidbladnir.Messaging.Abstractions
{
    /// <summary>
    ///     Internal wire envelope for Request/Response. It carries the correlation id and reply address
    ///     so the response can be delivered only to the requester that sent the request.
    /// </summary>
    internal sealed class RequestEnvelope
    {
        [JsonPropertyName("requestId")]
        public string RequestId { get; set; }

        [JsonPropertyName("requestType")]
        public string RequestType { get; set; }

        [JsonPropertyName("replyTo")]
        public string ReplyTo { get; set; }

        [JsonPropertyName("payload")]
        public string Payload { get; set; }
    }

    /// <summary>
    ///     Internal wire envelope for a Request/Response response or remote error.
    /// </summary>
    internal sealed class ResponseEnvelope
    {
        [JsonPropertyName("requestId")]
        public string RequestId { get; set; }

        [JsonPropertyName("payload")]
        public string Payload { get; set; }

        [JsonPropertyName("errorType")]
        public string ErrorType { get; set; }

        [JsonPropertyName("errorMessage")]
        public string ErrorMessage { get; set; }

        [JsonIgnore]
        public bool IsError => !string.IsNullOrEmpty(ErrorType) || ErrorMessage != null;
    }
}
