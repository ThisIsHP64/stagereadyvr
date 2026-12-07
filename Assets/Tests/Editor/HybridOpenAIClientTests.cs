using System;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine.Networking;

namespace StageReadyVR.Import.Tests
{
    /// <summary>
    /// What the coaching request sends to OpenAI. The client and the report live in
    /// Assembly-CSharp, which tests cannot reference, so they are reached by name.
    /// </summary>
    public class HybridOpenAIClientTests
    {
        const string FakeKey = "sk-test-0123456789abcdefABCDEF";

        static Type Client => Type.GetType("StageReadyVR.HybridScoring.HybridOpenAIClient, Assembly-CSharp", true);
        static Type Report => Type.GetType("StageReadyVR.Feedback.SessionReport, Assembly-CSharp", true);

        static int MaxChars => (int)Client.GetField("MaxTranscriptChars").GetValue(null);

        static string Trim(string transcript) =>
            (string)Client.GetMethod("TrimTranscript").Invoke(null, new object[] { transcript });

        static string Words(int count, string word)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < count; i++) sb.Append(word).Append(' ');
            return sb.ToString();
        }

        [Test]
        public void TenMinutesOfFastSpeechFitsWhole()
        {
            // 10 minutes at 200 wpm of six letter words, longer than typical speech
            string talk = Words(10 * 200, "speech");
            Assert.LessOrEqual(talk.Length, MaxChars);
            Assert.AreEqual(talk, Trim(talk));
        }

        [Test]
        public void OverlongTranscriptKeepsTheOpeningAndTheEnding()
        {
            string talk = "OPENING PROMISE " + Words(5000, "middle") + " CLOSING ANSWER";
            string sent = Trim(talk);
            Assert.LessOrEqual(sent.Length, MaxChars);
            StringAssert.StartsWith("OPENING PROMISE", sent);
            StringAssert.EndsWith("CLOSING ANSWER", sent);
            StringAssert.Contains("omitted", sent);
        }

        [Test]
        public void EmptyTranscriptIsSentAsEmpty()
        {
            Assert.AreEqual("", Trim(null));
            Assert.AreEqual("", Trim(""));
        }

        [Test]
        public void RequestExplainsUnmeasuredScoresAndCarriesTheWholeTranscript()
        {
            object report = Activator.CreateInstance(Report);
            Report.GetField("durationSeconds").SetValue(report, 600f);
            string talk = "We begin with a question. " + Words(1500, "detail") + " And that answers it.";
            Report.GetField("transcript").SetValue(report, talk);
            object scores = Report.GetField("scores").GetValue(report);
            scores.GetType().GetField("composure").SetValue(scores, -1f);
            // the scores are a struct, so the changed copy goes back into the report
            Report.GetField("scores").SetValue(report, scores);

            var args = new object[] { report, FakeKey, null };
            var request = (UnityWebRequest)Client.GetMethod("CreateRequest").Invoke(null, args);
            Assert.IsNotNull(request, (string)args[2]);
            try
            {
                string body = Encoding.UTF8.GetString(request.uploadHandler.data);
                StringAssert.Contains("A score of -1", body);
                StringAssert.Contains("And that answers it.", body);
                StringAssert.Contains("\\\"composureScore\\\":-1", body);
                StringAssert.DoesNotContain(FakeKey, body);
                Assert.AreEqual("Bearer " + FakeKey, request.GetRequestHeader("Authorization"));
            }
            finally
            {
                request.Dispose();
            }
        }

        const string Coaching =
            "{\"summary\":\"Steady talk.\",\"strengths\":[\"Clear pace\"],\"recommendations\":[\"Pause after key points\"]," +
            "\"conceptualContinuity\":{\"score\":82,\"assessable\":true,\"evidence\":\"Ideas {link} well.\",\"suggestion\":\"Add a bridge.\"}," +
            "\"curiosityClosure\":{\"score\":0,\"assessable\":false,\"evidence\":\"\",\"suggestion\":\"\"}}";

        // a reply shaped like the responses api, with the fields the client does not read
        static string Envelope(string text)
        {
            string escaped = text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n");
            return "{\"id\":\"resp_1\",\"object\":\"response\",\"created_at\":1765000000,\"status\":\"completed\",\"error\":null," +
                   "\"output\":[{\"id\":\"rs_1\",\"type\":\"reasoning\",\"summary\":[]},{\"id\":\"msg_1\",\"type\":\"message\",\"role\":\"assistant\"," +
                   "\"content\":[{\"type\":\"output_text\",\"annotations\":[],\"text\":\"" + escaped + "\"}]}]," +
                   "\"reasoning\":{\"effort\":\"none\"},\"text\":{\"format\":{\"type\":\"json_schema\",\"strict\":true}}," +
                   "\"usage\":{\"input_tokens\":900,\"output_tokens\":300},\"metadata\":{}}";
        }

        static object Parse(string body) => Client.GetMethod("ParseBody").Invoke(null, new object[] { body });
        static T Field<T>(object o, string name) => (T)o.GetType().GetField(name).GetValue(o);

        [Test]
        public void ResponsesApiReplyIsRead()
        {
            object fb = Parse(Envelope(Coaching));
            Assert.IsTrue(Field<bool>(fb, "ok"), Field<string>(fb, "error"));
            Assert.AreEqual("Steady talk.", Field<string>(fb, "summary"));
            object ccs = Field<object>(fb, "conceptualContinuity");
            Assert.AreEqual(82, Field<int>(ccs, "score"));
        }

        [Test]
        public void CoachingWrappedInExtraTextIsStillRead()
        {
            foreach (string text in new[] { "```json\n" + Coaching + "\n```", Coaching + " trailing", Coaching + Coaching })
            {
                object fb = Parse(Envelope(text));
                Assert.IsTrue(Field<bool>(fb, "ok"), text);
                Assert.AreEqual("Steady talk.", Field<string>(fb, "summary"));
            }
        }

        [Test]
        public void UnreadableRepliesFailWithTheirLayer()
        {
            Assert.AreEqual("AI response was empty.", Field<string>(Parse(""), "error"));
            Assert.AreEqual("Unable to parse coaching response.", Field<string>(Parse("{\"status\":"), "error"));
            Assert.AreEqual("Unable to parse coaching response.", Field<string>(Parse(Envelope("{\"summary\":\"cut off")), "error"));
            Assert.AreEqual("AI returned an invalid coaching format.", Field<string>(Parse(Envelope("{\"summary\":\"x\"}")), "error"));
            Assert.AreEqual("AI response was incomplete.", Field<string>(Parse("{\"status\":\"incomplete\",\"output\":[]}"), "error"));
        }

        [Test]
        public void JsonObjectIsFoundIgnoringBracesInsideStrings()
        {
            Func<string, string> extract = t => (string)Client.GetMethod("ExtractJsonObject").Invoke(null, new object[] { t });
            Assert.AreEqual("{\"a\":\"}{\\\"\"}", extract("x {\"a\":\"}{\\\"\"} y"));
            Assert.AreEqual("{\"a\":{\"b\":1}}", extract("{\"a\":{\"b\":1}}{\"c\":2}"));
            Assert.IsNull(extract("no object"));
            Assert.IsNull(extract("{\"open\":"));
        }
    }
}
