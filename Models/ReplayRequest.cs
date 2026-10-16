using System.Collections.Generic;

namespace HTTPRequestIT.Models
{
    public class ReplayRequest
    {
        public string Method { get; set; } = "GET";
        public string Url { get; set; } = "https://";
        public Dictionary<string, string> Headers { get; set; } = new Dictionary<string, string>();
        public string Body { get; set; } = "";
        public string ContentType { get; set; } = "application/json";
    }

    public class ReplayResponse
    {
        public int StatusCode { get; set; }
        public string StatusDescription { get; set; } = "";
        public double DurationMs { get; set; }
        public long Size { get; set; }
        public Dictionary<string, string> Headers { get; set; } = new Dictionary<string, string>();
        public string Body { get; set; } = "";
        public string ContentType { get; set; } = "";
        public string ErrorMessage { get; set; } = "";
    }
}
