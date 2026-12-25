using System;
using System.IO;
using System.Linq;
using Whenever;

namespace Tests
{
    static class StoreTests
    {
        public static void All()
        {
            foreach (string old in Directory.GetFiles(Store.Folder)) File.Delete(old);
            var store = new Store();
            store.Load();
            Run.Same(store.Rules.Count, 0, "starts empty");
            for (int i = 0; i < 300; i++) store.Rules.Add(ReaderTests.RandomRule());
            store.Rules[0].Runs = 5; store.Rules[0].Last = new DateTime(2026, 12, 25, 14, 2, 0); store.Rules[1].On = false;
            store.SaveRules();
            var again = new Store(); again.Load();
            Run.Same(string.Join("\n", again.Rules.Select(r => r.Id + r.On + r.Runs + r.Last + r.Meaning())), string.Join("\n", store.Rules.Select(r => r.Id + r.On + r.Runs + r.Last + r.Meaning())), "300 rules saved and loaded");

            string file = Path.Combine(Store.Folder, "rules.json");
            store.Rules.RemoveRange(3, 297); store.SaveRules();
            File.WriteAllText(file, "[{\"id\": \"x\", ");
            again = new Store(); again.Load();
            Run.Same(again.Rules.Count, 300, "a broken file: the one from before is used");
            Run.True(Directory.GetFiles(Store.Folder, "broken*").Length > 0, "and the broken one is kept");

            File.WriteAllText(file, "[{\"id\":\"new\",\"when\":{\"kind\":\"teleport\"},\"do\":[{\"kind\":\"mute\"}]}, 5, null, {\"id\":\"ok\",\"on\":true,\"when\":{\"kind\":\"lock\"},\"do\":[{\"kind\":\"mute\"}],\"back\":true}, {\"id\":\"bad\",\"on\":true,\"when\":{\"kind\":\"time\",\"at\":\"99:99\"},\"do\":[{\"kind\":\"mute\"}]}]");
            again = new Store(); again.Load();
            Run.Same(again.Rules.Count, 1, "rules it doesn't know are left out");
            again.SaveRules();
            Run.True(File.ReadAllText(file).Contains("teleport"), "but they stay in the file");

            store.Key = "sk-test-ü";
            Run.Same(store.Key, "sk-test-ü", "the key comes back");
            Run.True(!File.ReadAllText(Path.Combine(Store.Folder, "settings.json")).Contains("sk-test"), "the key isn't readable in the file");
            store.Key = ""; Run.Same(store.Key, "", "the key is gone");
            for (int i = 0; i < 250; i++) store.History.Add(new Entry { Time = DateTime.Now, Sentence = "s" + i, Words = "w", Ok = i % 2 == 0 });
            store.SaveHistory(); again = new Store(); again.Load();
            Run.Same(again.History.Count + again.History.Last().Sentence + again.History.Last().Ok, "200s249False", "history keeps the last 200");
        }
    }
}
