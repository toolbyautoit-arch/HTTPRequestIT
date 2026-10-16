using System;
using System.Collections.Generic;

namespace HTTPRequestIT.Models
{
    public class CapturedRequest
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public DateTime Timestamp { get; set; } = DateTime.Now;
        public string Method { get; set; } = "GET";
        public string Url { get; set; } = "";
        public string Host { get; set; } = "";
        public string Path { get; set; } = "";
        public int StatusCode { get; set; } = 0;
        public string StatusDescription { get; set; } = "";
        public string Protocol { get; set; } = "HTTP/1.1";
        public int ProcessId { get; set; } = 0;
        public string ProcessName { get; set; } = "";
        public Dictionary<string, string> RequestHeaders { get; set; } = new Dictionary<string, string>();
        public string RequestBody { get; set; } = "";
        public Dictionary<string, string> ResponseHeaders { get; set; } = new Dictionary<string, string>();
        public string ResponseBody { get; set; } = "";
        public string ContentType { get; set; } = "";
        public long ResponseSize { get; set; } = 0;
        public double DurationMs { get; set; } = 0;
        public bool IsMocked { get; set; } = false;
        public string ErrorMessage { get; set; } = "";
    }
}
