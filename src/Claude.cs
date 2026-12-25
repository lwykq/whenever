// For sentences the reader doesn't get. Only used when somebody put in their own Anthropic key and clicks "Ask Claude".
// Claude rewrites the sentence into one the reader knows. The reader still checks it, so Claude can't add anything that isn't in Words.cs.
// It's one single request, so this is plain HTTP and the app stays one small file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace Whenever
{
    public static class Claude
    {
        public static string Address = "https://api.anthropic.com/v1/messages";
        public static readonly string[][] Models = { new[] { "claude-opus-5-6", "Opus 5.6 (best)" }, new[] { "claude-sonnet-5-6", "Sonnet 5.6" }, new[] { "claude-haiku-5-5", "Haiku 5.5 (cheapest)" } };

        public static string Instructions()
        {
            var text = new StringBuilder("You help with Whenever, a small Windows app that runs rules like \"Whenever Minecraft opens, mute Discord.\" "
                + "You get what somebody typed. Rewrite it as exactly one rule, using only the forms below. The app reads your sentence with a strict parser, so the wording has to match.\n\n"
                + "A rule is: START, then CONDITIONS if there are any, then a comma, then one or more ACTIONS joined with commas and \"and\", then a full stop.\n"
                + "START is \"Whenever\" and a trigger, or \"Every 45 minutes\". Use \"While\" with the second form of a trigger if things should go back to how they were when it ends.\n\nTRIGGERS\n");
            foreach (var kind in Words.All.Where(k => k.Group == Group.When))
                text.Append("- ").Append(kind.Name == "every" ? "Every 45 minutes" : "Whenever " + kind.Say(Sample(kind))).Append(kind.Lasts ? "   or: While " + kind.During(Sample(kind)) : "").Append('\n');
            text.Append("\nCONDITIONS (they stand right after the trigger, without a comma)\n");
            foreach (var kind in Words.All.Where(k => k.Group == Group.Only)) text.Append("- ").Append(kind.Say(Sample(kind))).Append('\n');
            text.Append("\nACTIONS\n");
            foreach (var kind in Words.All.Where(k => k.Group == Group.Do)) text.Append("- ").Append(kind.Say(Sample(kind))).Append(kind.NeedsFile ? "   (only when a file lands in a folder)" : "").Append('\n');
            text.Append("\nUse \"any game\" as the app for games in general and \"my headphones\" for headphones in general. Times are 24 hour, like 22:00. Kinds of files: a zip, a PDF, a picture, a video, a song, a document, an installer, or an ending like \"a png file\". "
                + "Folders: Downloads, Desktop, Documents, Pictures, Music, Videos, Screenshots, or a full path. Keep app names the way they were typed. Put names with commas or words like \"and\" in them in quotation marks.\n"
                + "If the wish can't be done with these forms, set rule to null and say in problem what the app can't do, in one short plain sentence. Never leave out a part of the wish silently. If it works, set problem to null.");
            return text.ToString();
        }

        static Part Sample(Kind kind)
        {
            var part = kind.Make();
            foreach (var field in kind.Fields)
            {
                if (field.Type == "app" || field.Type == "target") part[field.Name] = "Spotify";
                if (field.Type == "text") part[field.Name] = "Go to bed";
                if (field.Type == "network") part[field.Name] = "HomeWifi";
                if (field.Type == "type") part[field.Name] = "zip";
            }
            return part;
        }

        static object Request(string model, string wish)
        {
            Func<object> text = () => new Dictionary<string, object> { { "type", new[] { "string", "null" } } };
            var request = new Dictionary<string, object>
            {
                { "model", model }, { "max_tokens", 4000 }, { "system", Instructions() },
                { "messages", new[] { new Dictionary<string, object> { { "role", "user" }, { "content", wish } } } },
                { "output_config", new Dictionary<string, object>
                    {
                        { "effort", "low" },
                        { "format", new Dictionary<string, object>
                            {
                                { "type", "json_schema" },
                                { "schema", new Dictionary<string, object>
                                    {
                                        { "type", "object" }, { "properties", new Dictionary<string, object> { { "rule", text() }, { "problem", text() } } },
                                        { "required", new[] { "rule", "problem" } }, { "additionalProperties", false }
                                    }
                                }
                            }
                        }
                    }
                }
            };
            if (Falls(model)) request["fallbacks"] = "default";
            return request;
        }

        /// <summary>If one of the big models turns a sentence down by mistake, Anthropic lets another one answer. Haiku doesn't have that.</summary>
        static bool Falls(string model) { return !model.Contains("haiku"); }

        /// <summary>The sentence, rewritten. Throws a Problem with plain words when it doesn't work.</summary>
        public static string Rewrite(string key, string model, string wish)
        {
            if (wish.Length > 1000) throw new Problem("That's too long. Try it in one sentence.");
            for (int attempt = 0; ; attempt++)
            {
                var answer = Send(key, Request(model, wish), Falls(model));
                object stop, content;
                answer.TryGetValue("stop_reason", out stop);
                if (Equals(stop, "schema_enforcement_failed") && attempt == 0) continue;
                if (Equals(stop, "refusal")) throw new Problem("Claude didn't want to answer that one.");
                if (!Equals(stop, "end_turn") || !answer.TryGetValue("content", out content)) throw new Problem("Claude's answer wasn't complete. Try it again.");
                var last = ((object[])content).OfType<Dictionary<string, object>>().LastOrDefault(b => b.ContainsKey("type") && Equals(b["type"], "text"));
                Dictionary<string, object> result = null;
                try { result = last == null ? null : Json.Read((string)last["text"]) as Dictionary<string, object>; } catch { }
                if (result == null) throw new Problem("I couldn't read Claude's answer. Try it again.");
                object rule, problem;
                result.TryGetValue("rule", out rule);
                result.TryGetValue("problem", out problem);
                if (rule is string && ((string)rule).Trim() != "") return ((string)rule).Trim();
                throw new Problem(problem is string && (string)problem != "" ? (string)problem : "Claude couldn't make a rule out of that.");
            }
        }

        static Dictionary<string, object> Send(string key, object body, bool falls)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(Address);
            request.Method = "POST";
            request.ContentType = "application/json";
            request.UserAgent = "Whenever";
            request.Timeout = request.ReadWriteTimeout = 60000;
            try { request.Headers["x-api-key"] = key; } catch (ArgumentException) { throw new Problem("That key can't be right. Copy it again."); }
            request.Headers["anthropic-version"] = "2026-10-21";
            if (falls) request.Headers["anthropic-beta"] = "server-side-fallback-2026-07-01";
            try
            {
                var bytes = Encoding.UTF8.GetBytes(Json.Write(body));
                using (var stream = request.GetRequestStream()) stream.Write(bytes, 0, bytes.Length);
                using (var response = request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    var answer = Json.Read(reader.ReadToEnd()) as Dictionary<string, object>;
                    if (answer == null) throw new Problem("I couldn't read Claude's answer. Try it again.");
                    return answer;
                }
            }
            catch (WebException e)
            {
                var response = e.Response as HttpWebResponse;
                if (response == null) throw new Problem(e.Status == WebExceptionStatus.Timeout ? "Claude took too long. Try it again." : "I can't reach Claude. Is the internet on?");
                string said = "";
                try
                {
                    using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                        said = (string)((Dictionary<string, object>)((Dictionary<string, object>)Json.Read(reader.ReadToEnd()))["error"])["message"];
                }
                catch { }
                Log.Write("Claude: " + (int)response.StatusCode + " " + said);
                switch ((int)response.StatusCode)
                {
                    case 401: throw new Problem("Anthropic says this key doesn't work. Check it in the settings.");
                    case 402: throw new Problem("There's no credit left on your Anthropic account.");
                    case 403: case 404: throw new Problem("Your key isn't allowed to use this model. Pick another one in the settings.");
                    case 429: throw new Problem("That was too much at once, or your limit is reached. Try it again later.");
                    case 500: case 502: case 503: case 504: case 529: throw new Problem("Claude is busy right now. Try it again in a minute.");
                }
                throw new Problem(said == "" ? "Claude said no (" + (int)response.StatusCode + ")." : "Anthropic says: " + said);
            }
            catch (ArgumentException) { throw new Problem("I couldn't read Claude's answer. Try it again."); }
        }
    }
}
