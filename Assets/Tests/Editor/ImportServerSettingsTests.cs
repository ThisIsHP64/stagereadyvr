using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using NUnit.Framework;
using StageReadyVR.Config;

namespace StageReadyVR.Import.Tests
{
    /// <summary>The one time api key form on the upload page.</summary>
    public class ImportServerSettingsTests
    {
        const string AaiKey = "aai_0123456789abcdef0123";
        const string OaiKey = "sk-test-0123456789abcdefABCDEF";

        string dir;
        LocalSecrets secrets;
        ImportServer server;
        HttpClient client;
        string baseUrl;
        string savedAaiEnv;
        string savedOaiEnv;

        static int FreePort()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }

        [SetUp]
        public void SetUp()
        {
            savedAaiEnv = Environment.GetEnvironmentVariable("ASSEMBLYAI_API_KEY");
            savedOaiEnv = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
            Environment.SetEnvironmentVariable("ASSEMBLYAI_API_KEY", null);
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", null);

            dir = Path.Combine(UnityEngine.Application.temporaryCachePath, "settings-tests-" + Guid.NewGuid().ToString("N"));
            secrets = new LocalSecrets(Path.Combine(dir, "config"));
            server = new ImportServer(new ImportStore(Path.Combine(dir, "imports")), secrets);
            Assert.IsTrue(server.Start("127.0.0.1", FreePort()), server.StartError);
            client = new HttpClient();
            baseUrl = "http://127.0.0.1:" + server.Port;
        }

        [TearDown]
        public void TearDown()
        {
            client.Dispose();
            server.Dispose();
            Environment.SetEnvironmentVariable("ASSEMBLYAI_API_KEY", savedAaiEnv);
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", savedOaiEnv);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }

        HttpResponseMessage Post(string json, string pin = null, string origin = null)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/settings")
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
            request.Headers.Add("X-Import-Pin", pin ?? server.Pin);
            if (origin != null) request.Headers.Add("Origin", origin);
            return client.SendAsync(request).GetAwaiter().GetResult();
        }

        static string Body(HttpResponseMessage r) => r.Content.ReadAsStringAsync().GetAwaiter().GetResult();

        [Test]
        public void SavesBothKeysAndNeverEchoesThem()
        {
            bool raised = false;
            server.SettingsChanged += () => raised = true;

            HttpResponseMessage r = Post("{\"assemblyai\":\"" + AaiKey + "\",\"openai\":\"" + OaiKey + "\"}");
            string body = Body(r);

            Assert.AreEqual(HttpStatusCode.OK, r.StatusCode, body);
            Assert.AreEqual(AaiKey, secrets.Get(LocalSecrets.AssemblyAi));
            Assert.AreEqual(OaiKey, secrets.Get(LocalSecrets.OpenAi));
            Assert.IsTrue(raised);
            StringAssert.DoesNotContain(AaiKey, body);
            StringAssert.DoesNotContain(OaiKey, body);
            StringAssert.Contains("AssemblyAI: set", body);
        }

        [Test]
        public void BlankFieldKeepsTheSavedKey()
        {
            secrets.Set(LocalSecrets.OpenAi, OaiKey, out _);
            HttpResponseMessage r = Post("{\"assemblyai\":\"" + AaiKey + "\",\"openai\":\"\"}");
            Assert.AreEqual(HttpStatusCode.OK, r.StatusCode);
            Assert.AreEqual(OaiKey, secrets.Get(LocalSecrets.OpenAi));
        }

        [Test]
        public void WrongPinIsRejected()
        {
            string wrong = server.Pin == "000000" ? "111111" : "000000";
            HttpResponseMessage r = Post("{\"openai\":\"" + OaiKey + "\"}", wrong);
            Assert.AreEqual(HttpStatusCode.Forbidden, r.StatusCode);
            Assert.IsNull(secrets.Get(LocalSecrets.OpenAi));
        }

        [Test]
        public void CrossSiteOriginIsRejected()
        {
            HttpResponseMessage r = Post("{\"openai\":\"" + OaiKey + "\"}", origin: "http://evil.example");
            Assert.AreEqual(HttpStatusCode.Forbidden, r.StatusCode);
            Assert.IsNull(secrets.Get(LocalSecrets.OpenAi));
        }

        [Test]
        public void MalformedKeyIsRefused()
        {
            HttpResponseMessage r = Post("{\"openai\":\"not a key\"}");
            Assert.AreEqual((HttpStatusCode)422, r.StatusCode);
            StringAssert.DoesNotContain("not a key", Body(r));
            Assert.IsNull(secrets.Get(LocalSecrets.OpenAi));
        }

        [Test]
        public void OversizedOrBrokenBodiesAreRefused()
        {
            Assert.AreEqual(HttpStatusCode.BadRequest, Post(new string('x', 5000)).StatusCode);
            Assert.AreEqual(HttpStatusCode.BadRequest, Post("{broken").StatusCode);
        }

        [Test]
        public void FormIsOffWithoutSecrets()
        {
            using (var plain = new ImportServer(new ImportStore(Path.Combine(dir, "plain"))))
            {
                Assert.IsTrue(plain.Start("127.0.0.1", FreePort()), plain.StartError);
                var request = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1:" + plain.Port + "/settings")
                {
                    Content = new StringContent("{}")
                };
                request.Headers.Add("X-Import-Pin", plain.Pin);
                Assert.AreEqual(HttpStatusCode.NotFound, client.SendAsync(request).GetAwaiter().GetResult().StatusCode);
            }
        }
    }
}
