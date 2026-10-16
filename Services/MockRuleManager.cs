using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using HTTPRequestIT.Models;

namespace HTTPRequestIT.Services
{
    public class MockRuleManager
    {
        private readonly List<MockRule> _rules = new List<MockRule>();
        private readonly object _lock = new object();

        public MockRuleManager()
        {
            // Seed a sample rule for testers
            _rules.Add(new MockRule
            {
                Id = "sample-mock-1",
                Name = "Sample 500 Server Error on /error",
                IsEnabled = false,
                UrlPattern = "*/api/error*",
                Method = "ALL",
                StatusCode = 500,
                DelayMs = 200,
                ResponseHeaders = new Dictionary<string, string> { { "Content-Type", "application/json" } },
                ResponseBody = "{\n  \"error\": \"Internal Server Error\",\n  \"code\": 500,\n  \"message\": \"Simulated failure for tester QA\"\n}"
            });
        }

        public List<MockRule> GetAllRules()
        {
            lock (_lock)
            {
                return _rules.Select(r => new MockRule
                {
                    Id = r.Id,
                    Name = r.Name,
                    IsEnabled = r.IsEnabled,
                    UrlPattern = r.UrlPattern,
                    Method = r.Method,
                    StatusCode = r.StatusCode,
                    DelayMs = r.DelayMs,
                    ResponseHeaders = new Dictionary<string, string>(r.ResponseHeaders),
                    ResponseBody = r.ResponseBody
                }).ToList();
            }
        }

        public void SaveRule(MockRule rule)
        {
            lock (_lock)
            {
                int index = _rules.FindIndex(r => r.Id == rule.Id);
                if (index >= 0)
                {
                    _rules[index] = rule;
                }
                else
                {
                    _rules.Add(rule);
                }
            }
        }

        public bool DeleteRule(string id)
        {
            lock (_lock)
            {
                return _rules.RemoveAll(r => r.Id == id) > 0;
            }
        }

        public void ToggleRule(string id, bool isEnabled)
        {
            lock (_lock)
            {
                var r = _rules.FirstOrDefault(x => x.Id == id);
                if (r != null) r.IsEnabled = isEnabled;
            }
        }

        public bool TryMatchRule(string url, string method, out MockRule? matchedRule)
        {
            matchedRule = null;
            lock (_lock)
            {
                foreach (var rule in _rules)
                {
                    if (!rule.IsEnabled) continue;

                    if (!string.Equals(rule.Method, "ALL", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(rule.Method, method, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (IsUrlMatched(url, rule.UrlPattern))
                    {
                        matchedRule = rule;
                        return true;
                    }
                }
            }
            return false;
        }

        private bool IsUrlMatched(string url, string pattern)
        {
            if (string.IsNullOrWhiteSpace(pattern) || pattern == "*") return true;

            try
            {
                // Convert wildcard pattern to regex
                string regexPattern = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
                return Regex.IsMatch(url, regexPattern, RegexOptions.IgnoreCase);
            }
            catch
            {
                return url.Contains(pattern, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
