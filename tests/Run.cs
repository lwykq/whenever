// The tests. "build test" runs all of them. No test framework, so there's nothing to install.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Tests
{
    static class Run
    {
        static int passed;
        static readonly List<string> failed = new List<string>();
        static string section = "";

        public static void True(bool ok, string what)
        {
            if (ok) { passed++; return; }
            failed.Add(section + ": " + what);
            Console.WriteLine("  FAILED  " + what);
        }

        public static void Same(object got, object wanted, string what)
        {
            True(Equals(got, wanted), what + (Equals(got, wanted) ? "" : "\n            wanted: " + wanted + "\n            got:    " + got));
        }

        [STAThread]
        static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            string data = Path.Combine(Path.GetTempPath(), "whenever-tests-" + Process.GetCurrentProcess().Id);
            Environment.SetEnvironmentVariable("WHENEVER_DATA", data);
            if (args.Contains("shots")) return Shots.All();
            var all = new Dictionary<string, Action>
            {
                { "reading", ReaderTests.All }, { "random", ReaderTests.BackAndForth }, { "nonsense", ReaderTests.Nonsense }, { "engine", EngineTests.All }, { "files", FileTests.All }, { "store", StoreTests.All }, { "claude", ClaudeTests.All }, { "pc", PcTests.All }
            };
            foreach (var test in all.Where(t => args.Length == 0 || args.Contains(t.Key)))
            {
                section = test.Key;
                int before = passed, wrong = failed.Count;
                var clock = Stopwatch.StartNew();
                try { test.Value(); }
                catch (Exception e) { True(false, "crashed: " + e); }
                Console.WriteLine("{0,-8} {1} passed, {2} failed, {3:0.0} s", test.Key, passed - before, failed.Count - wrong, clock.Elapsed.TotalSeconds);
            }
            try { Directory.Delete(data, true); } catch { }
            Console.WriteLine(failed.Count == 0 ? "All " + passed + " checks passed." : failed.Count + " of " + (passed + failed.Count) + " checks FAILED.");
            return failed.Count == 0 ? 0 : 1;
        }
    }
}
