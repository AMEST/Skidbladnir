using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Skidbladnir.Messaging.Abstractions
{
    /// <summary>
    ///     Shared <see cref="ActivitySource" /> and <see cref="Meter" /> for messaging transports.
    /// </summary>
    internal static class MessagingDiagnostics
    {
        public const string SourceName = "Skidbladnir.Messaging";
        public const string TransportTag = "messaging.transport";
        public const string RequestTypeTag = "messaging.request_type";
        public const string OutcomeTag = "messaging.outcome";

        public static readonly ActivitySource ActivitySource = new(SourceName);
        public static readonly Meter Meter = new(SourceName);

        public static readonly Counter<long> RequestsSent =
            Meter.CreateCounter<long>("skidbladnir.messaging.requests.sent");

        public static readonly Counter<long> RequestsCompleted =
            Meter.CreateCounter<long>("skidbladnir.messaging.requests.completed");

        public static readonly Counter<long> RequestsFailed =
            Meter.CreateCounter<long>("skidbladnir.messaging.requests.failed");

        public static readonly Counter<long> RequestsCancelled =
            Meter.CreateCounter<long>("skidbladnir.messaging.requests.cancelled");

        public static readonly Counter<long> RequestsHandled =
            Meter.CreateCounter<long>("skidbladnir.messaging.requests.handled");

        public static Activity StartRequestSendActivity(string transport, string requestType)
        {
            var activity = ActivitySource.StartActivity("messaging.request.send", ActivityKind.Client);
            activity?.SetTag(TransportTag, transport);
            activity?.SetTag(RequestTypeTag, requestType);
            return activity;
        }

        public static Activity StartRequestHandleActivity(string transport, string requestType)
        {
            var activity = ActivitySource.StartActivity("messaging.request.handle", ActivityKind.Consumer);
            activity?.SetTag(TransportTag, transport);
            activity?.SetTag(RequestTypeTag, requestType);
            return activity;
        }

        public static void RecordRequestSent(string transport, string requestType)
        {
            RequestsSent.Add(1,
                new KeyValuePair<string, object>(TransportTag, transport),
                new KeyValuePair<string, object>(RequestTypeTag, requestType));
        }

        public static void RecordRequestCompleted(string transport, string requestType)
        {
            RequestsCompleted.Add(1,
                new KeyValuePair<string, object>(TransportTag, transport),
                new KeyValuePair<string, object>(RequestTypeTag, requestType));
        }

        public static void RecordRequestFailed(string transport, string requestType)
        {
            RequestsFailed.Add(1,
                new KeyValuePair<string, object>(TransportTag, transport),
                new KeyValuePair<string, object>(RequestTypeTag, requestType));
        }

        public static void RecordRequestCancelled(string transport, string requestType)
        {
            RequestsCancelled.Add(1,
                new KeyValuePair<string, object>(TransportTag, transport),
                new KeyValuePair<string, object>(RequestTypeTag, requestType));
        }

        public static void RecordRequestHandled(string transport, string requestType, string outcome)
        {
            RequestsHandled.Add(1,
                new KeyValuePair<string, object>(TransportTag, transport),
                new KeyValuePair<string, object>(RequestTypeTag, requestType),
                new KeyValuePair<string, object>(OutcomeTag, outcome));
        }
    }
}
