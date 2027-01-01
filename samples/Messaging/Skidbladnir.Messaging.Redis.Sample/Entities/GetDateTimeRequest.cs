namespace Skidbladnir.Messaging.Redis.Sample.Entities
{
    /// <summary>
    /// Request sent with IRequestSender (Request/Response). Exactly one handler runs and returns
    /// the response to the caller that sent this request.
    /// </summary>
    public class GetDateTimeRequest
    {
        public string RequestedBy { get; set; }
    }
}
