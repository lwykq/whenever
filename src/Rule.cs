// What a rule is made of. A rule is one trigger, maybe some conditions, and one or more things to do.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;

namespace Whenever
{
    /// <summary>One piece of a rule, like "app_opens" with app = Minecraft. Words.cs knows all the kinds there are.</summary>
    public class Part
    {
        public string Kind;
        public Dictionary<string, string> Values = new Dictionary<string, string>();

        public Part(string kind, params string[] pairs)
        {
            Kind = kind;
            for (int i = 0; i + 1 < pairs.Length; i += 2) Values[pairs[i]] = pairs[i + 1];
        }

        public string this[string name]
        {
            get { string value; return Values.TryGetValue(name, out value) && value != null ? value : ""; }
            set { Values[name] = value; }
        }

        public int Number(string name)
        {
            int number;
            return int.TryParse(this[name], out number) ? number : 0;
        }

        public Part Copy()
        {
            var copy = new Part(Kind);
            foreach (var pair in Values) copy.Values[pair.Key] = pair.Value;
            return copy;
        }

        public override string ToString()
        {
            return Kind + "(" + string.Join(", ", Values.OrderBy(p => p.Key).Select(p => p.Key + "=" + p.Value)) + ")";
        }

        public Dictionary<string, object> ToJson()
        {
            var json = new Dictionary<string, object> { { "kind", Kind } };
            foreach (var pair in Values) json[pair.Key] = pair.Value;
            return json;
        }

        public static Part FromJson(object from)
        {
            var json = from as Dictionary<string, object>;
            if (json == null || !json.ContainsKey("kind")) return null;
            var part = new Part(Convert.ToString(json["kind"]));
            if (Words.Get(part.Kind) == null) return null;
            foreach (var pair in json) if (pair.Key != "kind") part[pair.Key] = Convert.ToString(pair.Value);
            return part;
        }
    }

    public class Rule
    {
        public string Id = Guid.NewGuid().ToString("N").Substring(0, 12);
        public bool On = true;
        public Part When;
        public List<Part> Only = new List<Part>();
        public List<Part> Do = new List<Part>();
        /// <summary>Put things back when the trigger ends. That makes it a "While" rule.</summary>
        public bool Back;
        public int Runs;
        public DateTime? Last;

        /// <summary>"While" only makes sense when the trigger can end and there is something to put back.</summary>
        public Rule Tidy()
        {
            Back = Back && When != null && Words.Get(When.Kind).Lasts && Do.Any(d => Words.Get(d.Kind).Returns);
            return this;
        }

        public Rule Copy()
        {
            return new Rule
            {
                Id = Id, On = On, When = When == null ? null : When.Copy(), Back = Back, Runs = Runs, Last = Last,
                Only = Only.Select(p => p.Copy()).ToList(), Do = Do.Select(p => p.Copy()).ToList()
            };
        }

        /// <summary>The same rule or not, no matter how often it ran.</summary>
        public string Meaning()
        {
            return When + " | " + string.Join(" + ", Only) + " | " + string.Join(" + ", Do) + " | " + Back;
        }

        public Dictionary<string, object> ToJson()
        {
            return new Dictionary<string, object>
            {
                { "id", Id }, { "on", On }, { "sentence", Words.Plain(this) }, { "when", When.ToJson() },
                { "only", Only.Select(p => p.ToJson()).ToList() }, { "do", Do.Select(p => p.ToJson()).ToList() },
                { "back", Back }, { "runs", Runs }, { "last", Last.HasValue ? Last.Value.ToString("s") : null }
            };
        }

        public static Rule FromJson(object from)
        {
            var json = from as Dictionary<string, object>;
            if (json == null) return null;
            Func<string, object> get = name => json.ContainsKey(name) ? json[name] : null;
            var rule = new Rule { When = Part.FromJson(get("when")), On = Equals(get("on"), true), Back = Equals(get("back"), true) };
            if (get("id") is string && (string)get("id") != "") rule.Id = (string)get("id");
            foreach (var item in Items(get("only"))) { var part = Part.FromJson(item); if (part == null) return null; rule.Only.Add(part); }
            foreach (var item in Items(get("do"))) { var part = Part.FromJson(item); if (part == null) return null; rule.Do.Add(part); }
            if (get("runs") is int) rule.Runs = (int)get("runs");
            DateTime last;
            if (DateTime.TryParse(get("last") as string, out last)) rule.Last = last;
            if (rule.When == null || rule.Do.Count == 0) return null;
            return Words.Problem(rule) == null ? rule.Tidy() : null;
        }

        static IEnumerable<object> Items(object list)
        {
            var items = list as System.Collections.IEnumerable;
            return items == null ? new object[0] : items.Cast<object>();
        }
    }

    public static class Json
    {
        static JavaScriptSerializer Tool() { return new JavaScriptSerializer { MaxJsonLength = 50000000 }; }
        public static string Write(object value) { return Tool().Serialize(value); }
        public static object Read(string text) { return Tool().DeserializeObject(text); }
    }
}
