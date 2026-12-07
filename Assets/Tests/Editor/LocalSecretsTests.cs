using System;
using System.IO;
using NUnit.Framework;
using StageReadyVR.Config;
using UnityEngine;

namespace StageReadyVR.Import.Tests
{
    public class LocalSecretsTests
    {
        const string AaiKey = "aai_0123456789abcdef0123";
        const string OaiKey = "sk-test-0123456789abcdefABCDEF";

        string dir;
        string savedAaiEnv;
        string savedOaiEnv;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(Application.temporaryCachePath, "secrets-tests-" + Guid.NewGuid().ToString("N"));
            // the machine running the tests may export real keys, which would mask the file
            savedAaiEnv = Environment.GetEnvironmentVariable("ASSEMBLYAI_API_KEY");
            savedOaiEnv = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
            Environment.SetEnvironmentVariable("ASSEMBLYAI_API_KEY", null);
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", null);
        }

        [TearDown]
        public void TearDown()
        {
            Environment.SetEnvironmentVariable("ASSEMBLYAI_API_KEY", savedAaiEnv);
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", savedOaiEnv);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }

        [Test]
        public void SavedKeysSurviveANewInstance()
        {
            var first = new LocalSecrets(dir);
            Assert.IsTrue(first.Set(LocalSecrets.AssemblyAi, AaiKey, out string e1), e1);
            Assert.IsTrue(first.Set(LocalSecrets.OpenAi, "  " + OaiKey + "\n", out string e2), e2);

            var second = new LocalSecrets(dir);
            Assert.AreEqual(AaiKey, second.Get(LocalSecrets.AssemblyAi));
            Assert.AreEqual(OaiKey, second.Get(LocalSecrets.OpenAi));
            Assert.IsTrue(second.HasAll);
        }

        [Test]
        public void SettingOneKeyKeepsTheOther()
        {
            var secrets = new LocalSecrets(dir);
            secrets.Set(LocalSecrets.AssemblyAi, AaiKey, out _);
            secrets.Set(LocalSecrets.OpenAi, OaiKey, out _);
            Assert.AreEqual(AaiKey, secrets.Get(LocalSecrets.AssemblyAi));
        }

        [Test]
        public void EmptyValueClearsAKey()
        {
            var secrets = new LocalSecrets(dir);
            secrets.Set(LocalSecrets.OpenAi, OaiKey, out _);
            Assert.IsTrue(secrets.Set(LocalSecrets.OpenAi, "", out _));
            Assert.IsNull(secrets.Get(LocalSecrets.OpenAi));
            Assert.IsFalse(secrets.HasAll);
        }

        [Test]
        public void MalformedKeysAreRefusedWithoutQuotingThem()
        {
            var secrets = new LocalSecrets(dir);
            Assert.IsFalse(secrets.Set(LocalSecrets.OpenAi, "short", out string error));
            StringAssert.DoesNotContain("short", error);
            Assert.IsFalse(secrets.Set(LocalSecrets.OpenAi, "has a space in the middle of it", out _));
            Assert.IsFalse(secrets.Set("other", OaiKey, out _));
            Assert.IsFalse(File.Exists(secrets.FilePath));
        }

        [Test]
        public void LooksLikeKeyChecksLengthAndCharacters()
        {
            Assert.IsTrue(LocalSecrets.LooksLikeKey(OaiKey));
            Assert.IsFalse(LocalSecrets.LooksLikeKey(null));
            Assert.IsFalse(LocalSecrets.LooksLikeKey("0123456789abcde"));
            Assert.IsFalse(LocalSecrets.LooksLikeKey(new string('a', 513)));
            Assert.IsFalse(LocalSecrets.LooksLikeKey("0123456789abcdef\t"));
        }

        [Test]
        public void EnvironmentVariableIsTheFallback()
        {
            var secrets = new LocalSecrets(dir);
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", OaiKey);
            Assert.AreEqual(OaiKey, secrets.Get(LocalSecrets.OpenAi));

            // a saved key wins over the environment
            secrets.Set(LocalSecrets.OpenAi, "sk-saved-0123456789abcdefXYZ", out _);
            Assert.AreEqual("sk-saved-0123456789abcdefXYZ", secrets.Get(LocalSecrets.OpenAi));
        }

        [Test]
        public void CorruptFileReadsAsEmpty()
        {
            var secrets = new LocalSecrets(dir);
            Directory.CreateDirectory(dir);
            File.WriteAllText(secrets.FilePath, "{not json");
            Assert.IsNull(secrets.Get(LocalSecrets.AssemblyAi));
            Assert.IsTrue(secrets.Set(LocalSecrets.AssemblyAi, AaiKey, out _));
            Assert.AreEqual(AaiKey, secrets.Get(LocalSecrets.AssemblyAi));
        }

        [Test]
        public void DefaultFileLivesOutsideTheProject()
        {
            string file = Path.GetFullPath(LocalSecrets.Default.FilePath);
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            Assert.IsFalse(file.StartsWith(project, StringComparison.OrdinalIgnoreCase), file);
            StringAssert.StartsWith(Path.GetFullPath(Application.persistentDataPath), file);
        }

        [Test]
        public void NoSecretFilesAreInResources()
        {
            // the build guard lives in the editor assembly, which tests cannot reference, so it is found by name
            Type guard = Type.GetType("SecretsBuildGuard, Assembly-CSharp-Editor");
            Assert.IsNotNull(guard, "SecretsBuildGuard is missing");
            var offenders = (string[])guard.GetMethod("FindOffenders").Invoke(null, new object[] { false });
            CollectionAssert.IsEmpty(offenders, string.Join(", ", offenders));

            var looks = guard.GetMethod("LooksSecret");
            Assert.IsTrue((bool)looks.Invoke(null, new object[] { "openai_key.txt", false }));
            Assert.IsTrue((bool)looks.Invoke(null, new object[] { "live_relay_config.json", false }));
            Assert.IsFalse((bool)looks.Invoke(null, new object[] { "live_relay_config.json", true }));
            Assert.IsFalse((bool)looks.Invoke(null, new object[] { "keyboard.png", false }));
        }
    }
}
