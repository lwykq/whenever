using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using Whenever;

namespace Tests
{
    /// <summary>Talks to a pretend Anthropic on this PC, so it costs nothing and needs no key.</summary>
    static class ClaudeTests
    {
        public static void All()
        {
            Run.True(Claude.Instructions().Contains("- Whenever Spotify opens   or: While Spotify is open"), "the instructions list the triggers");
            foreach (string line in Claude.Instructions().Split('\n')) if (line.StartsWith("- Whenever ") || line.StartsWith("- Every "))
            {
                string sentence = line.Substring(2).Split(new[] { "   or: " }, StringSplitOptions.None)[0];
                var reading = ReaderTests.Make().Read(sentence + ", mute the PC.");
                Run.True(reading.Rule != null, "Claude's forms can be read: " + sentence + " " + reading.Problem);
            }
            using (var server = new HttpListener())
            {
                server.Prefixes.Add("http://localhost:48731/");
                server.Start();
                var answers = new Queue<KeyValuePair<int, string>>();
                string asked = "", key = "", version = "", beta = "";
                var thread = new Thread(() =>
                {
                    try
                    {
                        while (true)
                        {
                            var context = server.GetContext();
                            asked = new StreamReader(context.Request.InputStream, Encoding.UTF8).ReadToEnd();
                            key = context.Request.Headers["x-api-key"]; version = context.Request.Headers["anthropic-version"]; beta = context.Request.Headers["anthropic-beta"];
                            var answer = answers.Dequeue();
                            context.Response.StatusCode = answer.Key;
                            var bytes = Encoding.UTF8.GetBytes(answer.Value);
                            context.Response.OutputStream.Write(bytes, 0, bytes.Length);
                            context.Response.Close();
                        }
                    }
                    catch { }
                }) { IsBackground = true };
                thread.Start();
                string before = Claude.Address;
                Claude.Address = "http://localhost:48731/v1/messages";
                Func<string, string, string> message = (text, stop) => Json.Write(new Dictionary<string, object> { { "stop_reason", stop }, { "content", new object[] { new Dictionary<string, object> { { "type", "thinking" }, { "thinking", "" } }, new Dictionary<string, object> { { "type", "text" }, { "text", text } } } } });
                Func<int, string, string> ask = (status, body) => { answers.Enqueue(new KeyValuePair<int, string>(status, body)); try { return Claude.Rewrite("k1", "claude-opus-5-6", "wish \"é\""); } catch (Problem e) { return "Problem: " + e.Message; } };

                Run.Same(ask(200, message("{\"rule\":\" While Spotify is open, mute the PC. \",\"problem\":null}", "end_turn")), "While Spotify is open, mute the PC.", "a rule");
                Run.Same(key + version, "k12026-10-21", "headers");
                var sent = (Dictionary<string, object>)Json.Read(asked);
                Run.Same(((Dictionary<string, object>)((object[])sent["messages"])[0])["content"], "wish \"é\"", "only the sentence is sent");
                Run.True(beta == "server-side-fallback-2026-07-01" && Equals(sent["fallbacks"], "default"), "another model may answer");
                answers.Enqueue(new KeyValuePair<int, string>(200, message("{\"rule\":\"x\",\"problem\":null}", "end_turn"))); Claude.Rewrite("k", "claude-haiku-5-5", "w");
                Run.True(beta == null && !asked.Contains("fallbacks"), "but not with Haiku");
                Run.Same(ask(200, message("{\"rule\":null,\"problem\":\"It can't make coffee.\"}", "end_turn")), "Problem: It can't make coffee.", "can't be done");
                answers.Enqueue(new KeyValuePair<int, string>(200, message("", "schema_enforcement_failed")));
                Run.Same(ask(200, message("{\"rule\":\"x\",\"problem\":null}", "end_turn")), "x", "tries again once when the form was wrong");
                Run.True(ask(200, message("", "refusal")).Contains("didn't want"), "refused");
                Run.True(ask(200, message("{\"rule\":\"Whene", "max_tokens")).Contains("wasn't complete"), "cut off");
                Run.True(ask(200, "<html>").Contains("couldn't read"), "not JSON");
                Run.True(ask(200, "[]").Contains("couldn't read"), "wrong JSON");
                Run.True(ask(200, message("no json", "end_turn")).Contains("couldn't read"), "text instead of JSON");
                Run.True(ask(401, "{\"error\":{\"message\":\"invalid x-api-key\"}}").Contains("key doesn't work"), "wrong key");
                Run.True(ask(402, "{}").Contains("no credit"), "no credit");
                Run.True(ask(404, "{}").Contains("model"), "no such model");
                Run.True(ask(429, "{}").Contains("limit"), "too much");
                Run.True(ask(529, "").Contains("busy"), "busy");
                Run.True(ask(400, "{\"error\":{\"message\":\"credit balance is too low\"}}").Contains("credit balance is too low"), "anything else is passed on");
                server.Stop();
                Run.True(ask(200, "").Contains("can't reach"), "offline");
                answers.Clear();
                try { Claude.Rewrite("a\nb", "m", "w"); Run.True(false, "a key with a line break"); } catch (Problem) { Run.True(true, ""); }
                Claude.Address = before;
            }
        }
    }
}
