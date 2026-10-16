using System;
using System.Collections.Generic;

namespace HTTPRequestIT.Models
{
    public class MockRule
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "New Mock Rule";
        public bool IsEnabled { get; set; } = true;
        public string UrlPattern { get; set; } = "*";
        public string Method { get; set; } = "ALL"; // ALL, GET, POST, etc.
        public int StatusCode { get; set; } = 200;
        public int DelayMs { get; set; } = 0;
        public Dictionary<string, string> ResponseHeaders { get; set; } = new Dictionary<string, string>
        {
            { "Content-Type", "application/json" },
            { "Access-Control-Allow-Origin", "*" }
        };
        public string ResponseBody { get; set; } = "{\n  \"message\": \"Mocked by HTTPRequestIT\",\n  \"status\": \"success\"\n}";
    }
}
