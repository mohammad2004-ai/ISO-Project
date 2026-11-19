using System;
using System.Collections.Concurrent;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Tasks;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Tests
{
    public static class TestAuthHelper
    {
        public const string DevSecret = "ZU_ISO_DEV_PROTECTED_SECRET_KEY_9921";
        private static readonly ConcurrentDictionary<string, string> TokenCache = new();

        public static async Task<string> GetTokenAsync(HttpClient client, string username = "qm.dev")
        {
            if (TokenCache.TryGetValue(username, out var cachedToken))
            {
                return cachedToken;
            }

            var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/dev-login")
            {
                Content = JsonContent.Create(new DevLoginRequestDto
                {
                    Username = username,
                    DevSecret = DevSecret
                })
            };
            request.Headers.Add("X-Dev-Secret", DevSecret);

            var response = await client.SendAsync(request);
            response.EnsureSuccessStatusCode();

            var authResponse = await response.Content.ReadFromJsonAsync<AuthTokenResponseDto>();
            if (authResponse == null || string.IsNullOrEmpty(authResponse.AccessToken))
            {
                throw new InvalidOperationException($"Failed to acquire token for test user {username}");
            }

            TokenCache[username] = authResponse.AccessToken;
            return authResponse.AccessToken;
        }

        public static async Task<HttpClient> CreateAuthenticatedClientAsync(HttpClient client, string username = "qm.dev")
        {
            var token = await GetTokenAsync(client, username);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }
    }
}

