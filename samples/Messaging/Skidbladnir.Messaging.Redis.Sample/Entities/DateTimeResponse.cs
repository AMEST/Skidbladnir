using System;

namespace Skidbladnir.Messaging.Redis.Sample.Entities
{
    public class DateTimeResponse
    {
        public DateTime Date { get; set; }

        public string HandledBy { get; set; }
    }
}
