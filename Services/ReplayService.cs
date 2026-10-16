using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using HTTPRequestIT.Models;

namespace HTTPRequestIT.Services
{
    public class ReplayService
    {
        private static readonly HttpClientHandler _handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => true,
            AllowAutoRedirect = false
        };

        private static readonly HttpClient _client = new HttpClient(_handler)
        {
            Timeout = TimeSpan.FromSeconds(30)
        };

        public async Task<ReplayResponse> SendRequestAsync(ReplayRequest request)
        {
            var result = new ReplayResponse();
            var sw = Stopwatch.StartNew();

            try
            {
                var method = new HttpMethod(request.Method.ToUpperInvariant());
                using var reqMsg = new HttpRequestMessage(method, request.Url);

                // Add headers
                if (request.Headers != null)
                {
                    foreach (var kvp in request.Headers)
                    {
                        if (string.IsNullOrWhiteSpace(kvp.Key)) continue;

                        if (kvp.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
                        {
                            // Handled when setting content
                            continue;
                        }

                        if (!reqMsg.Headers.TryAddWithoutValidation(kvp.Key, kvp.Value))
                        {
                            reqMsg.Content?.Headers.TryAddWithoutValidation(kvp.Key, kvp.Value);
                        }
                    }
                }

                // Add body for POST, PUT, PATCH, etc.
                if (method != HttpMethod.Get && method != HttpMethod.Head && !string.IsNullOrEmpty(request.Body))
                {
                    string contentType = string.IsNullOrWhiteSpace(request.ContentType) ? "application/json" : request.ContentType;
                    reqMsg.Content = new StringContent(request.Body, Encoding.UTF8, contentType);
                }

                using var respMsg = await _client.SendAsync(reqMsg);
                sw.Stop();

                result.StatusCode = (int)respMsg.StatusCode;
                result.StatusDescription = respMsg.ReasonPhrase ?? respMsg.StatusCode.ToString();
                result.DurationMs = Math.Round(sw.Elapsed.TotalMilliseconds, 1);

                // Extract response headers
                foreach (var h in respMsg.Headers)
                {
                    result.Headers[h.Key] = string.Join(", ", h.Value);
                }
                if (respMsg.Content?.Headers != null)
                {
                    foreach (var h in respMsg.Content.Headers)
                    {
                        result.Headers[h.Key] = string.Join(", ", h.Value);
                        if (h.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
                        {
                            result.ContentType = string.Join(", ", h.Value);
                        }
                    }
                }

                // Read body
                if (respMsg.Content != null)
                {
                    byte[] bytes = await respMsg.Content.ReadAsByteArrayAsync();
                    result.Size = bytes.LongLength;
                    result.Body = Encoding.UTF8.GetString(bytes);
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                result.DurationMs = Math.Round(sw.Elapsed.TotalMilliseconds, 1);
                result.ErrorMessage = ex.Message;
            }

            return result;
        }
    }
}
