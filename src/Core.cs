using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading;

namespace Shoal
{
    public sealed class Source
    {
        public string Path, Code = "ready", Charset = "";
        public int Lines, Count, Kept;
        public readonly List<int> Marks = new List<int>();
        public Source(string path) { Path = path; }
        public string Name { get { return System.IO.Path.GetFileName(Path); } }
        public string Folder { get { return System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(Path)); } }
    }

    public sealed class Match
    {
        public Source Source;
        public int Line, Column;
        public string Before, Text, After;
    }

    public sealed class Scan
    {
        public readonly List<Source> Files = new List<Source>();
        public readonly List<Match> Hits = new List<Match>();
        public string Query;
        public bool Exact;
        public long Total { get { return Files.Sum(f => (long)f.Count); } }
        public bool Limited { get { return Total > Hits.Count; } }
        public int Skipped { get { return Files.Count(f => f.Code != "ok"); } }
    }

    public static class Engine
    {
        public const int MaxFiles = 256;
        const long MaxSize = 256L * 1024 * 1024;
        const int MaxChars = 65536, MaxHits = 10000, TextBudget = 8000000;
        const string Header = "LXLineShoal/1";
        static readonly UTF8Encoding Strict = new UTF8Encoding(false, true);
        static readonly char[] Invalid = Path.GetInvalidFileNameChars();
        static readonly char[] Breaks = { '\r', '\n' };

        // Syntax checks must not probe paths from an unconfirmed manifest.
        public static string Validate(string path)
        {
            if (String.IsNullOrEmpty(path) || path.Length < 4 || path.Length >= 260 ||
                !((path[0] >= 'A' && path[0] <= 'Z') || (path[0] >= 'a' && path[0] <= 'z')) ||
                path[1] != ':' || path[2] != '\\') throw new InvalidDataException();
            foreach (string part in path.Substring(3).Split('\\'))
            {
                if (part.Length == 0 || part.IndexOfAny(Invalid) >= 0 || part.EndsWith(".") ||
                    part.EndsWith(" ") || part.Any(c => (c >= '\u202a' && c <= '\u202e') ||
                        (c >= '\u2066' && c <= '\u2069') || c == '\u2028' || c == '\u2029'))
                    throw new InvalidDataException();
                string stem = part.Split('.')[0].Trim().ToUpperInvariant();
                if (stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" ||
                    stem == "CONIN$" || stem == "CONOUT$" || (stem.Length == 4 &&
                    (stem.StartsWith("COM") || stem.StartsWith("LPT")) && "0123456789¹²³".Contains(stem[3])))
                    throw new InvalidDataException();
            }
            return path;
        }

        static void CheckLocal(string path, bool output)
        {
            Validate(path);
            var drive = new DriveInfo(path.Substring(0, 3));
            if (drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable)
                throw new InvalidDataException();
            int pos = 3;
            while ((pos = path.IndexOf('\\', pos)) >= 0)
            {
                if ((File.GetAttributes(path.Substring(0, pos)) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException();
                pos++;
            }
            FileAttributes flags;
            try { flags = File.GetAttributes(path); }
            catch (FileNotFoundException) { if (output) return; throw; }
            if ((flags & (FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Offline)) != 0)
                throw new InvalidDataException();
        }

        public static string Inspect(string path)
        {
            try
            {
                CheckLocal(path, false);
                return new FileInfo(path).Length > MaxSize ? "large" : "ready";
            }
            catch (Exception ex) { return Reason(ex); }
        }

        static string Reason(Exception ex)
        {
            if (ex is FileNotFoundException || ex is DirectoryNotFoundException) return "missing";
            if (ex is DecoderFallbackException) return "encoding";
            if (ex is InvalidDataException) return "unsupported";
            return "unreadable";
        }

        public static string[] ReadScope(string path)
        {
            CheckLocal(path, false);
            using (var input = File.OpenRead(path))
            {
                if (input.Length > 256 * 1024) throw new InvalidDataException();
                using (var reader = new StreamReader(input, Strict, false))
                {
                    if (reader.ReadLine() != Header) throw new InvalidDataException();
                    var list = new List<string>();
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (list.Count >= MaxFiles || list.Contains(line, StringComparer.OrdinalIgnoreCase))
                            throw new InvalidDataException();
                        list.Add(Validate(line));
                    }
                    if (list.Count == 0) throw new InvalidDataException();
                    return list.ToArray();
                }
            }
        }

        static void Write(string path, IEnumerable<string> inputs, Action<StreamWriter> write)
        {
            CheckLocal(path, true);
            if (inputs.Contains(path, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException();
            string temp = Path.Combine(Path.GetDirectoryName(path), Path.GetRandomFileName());
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                try { using (var writer = new StreamWriter(file, Strict)) write(writer); }
                catch { file.Close(); File.Delete(temp); throw; }
            }
            try
            {
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        public static void SaveScope(string path, string[] files)
        {
            if (files.Length == 0 || files.Length > MaxFiles ||
                files.Distinct(StringComparer.OrdinalIgnoreCase).Count() != files.Length)
                throw new InvalidDataException();
            Write(path, files, w => {
                w.WriteLine(Header);
                foreach (var file in files) w.WriteLine(Validate(file));
            });
        }

        public static Scan Search(string[] paths, string query, bool exact,
            CancellationToken token, Action<int> progress)
        {
            if (String.IsNullOrEmpty(query) || paths.Length > MaxFiles) throw new ArgumentException();
            var scan = new Scan { Query = query, Exact = exact };
            int remaining = TextBudget;
            foreach (string path in paths)
            {
                token.ThrowIfCancellationRequested();
                if (progress != null) progress(scan.Files.Count);
                var file = new Source(path);
                int start = scan.Hits.Count, budget = remaining;
                try
                {
                    CheckLocal(path, false);
                    using (var stream = File.OpenRead(path))
                        file.Code = Read(stream, file, scan, token, ref remaining);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { file.Code = Reason(ex); }
                // A late decoding error invalidates the entire file, including earlier hits.
                if (file.Code != "ok")
                {
                    scan.Hits.RemoveRange(start, scan.Hits.Count - start);
                    remaining = budget;
                    file.Marks.Clear();
                    file.Count = file.Kept = file.Lines = 0;
                }
                scan.Files.Add(file);
            }
            token.ThrowIfCancellationRequested();
            return scan;
        }

        static string Read(FileStream stream, Source file, Scan scan, CancellationToken token, ref int remaining)
        {
            if (stream.Length > MaxSize) return "large";
            byte[] head = new byte[4];
            int n = stream.Read(head, 0, 4);
            int skip = 0;
            Encoding codec = Strict;
            file.Charset = "UTF-8";
            if (n == 4 && ((head[0] == 255 && head[1] == 254 && head[2] == 0 && head[3] == 0) ||
                           (head[0] == 0 && head[1] == 0 && head[2] == 254 && head[3] == 255))) return "encoding";
            if (n >= 2 && ((head[0] == 255 && head[1] == 254) || (head[0] == 254 && head[1] == 255)))
            {
                bool big = head[0] == 254;
                file.Charset = big ? "UTF-16 BE" : "UTF-16 LE";
                codec = new UnicodeEncoding(big, false, true);
                skip = 2;
            }
            else if (n >= 3 && head[0] == 239 && head[1] == 187 && head[2] == 191) skip = 3;
            else
            {
                byte[] sample = new byte[4096];
                stream.Position = 0;
                int length = stream.Read(sample, 0, sample.Length);
                if (Array.IndexOf(sample, (byte)0, 0, length) != -1) return "binary";
            }
            stream.Position = skip;
            var mode = scan.Exact ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            string previous = null;
            Match pending = null;
            using (var reader = new StreamReader(stream, codec, false, 32768))
            {
                var buffer = new char[32768];
                var tail = new StringBuilder();
                bool cr = false;
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    int size = reader.Read(buffer, 0, buffer.Length);
                    string chunk = new string(buffer, 0, size);
                    int pos = 0;
                    while (pos < size || (size == 0 && tail.Length > 0))
                    {
                        if (cr && size > 0 && chunk[pos] == '\n') { pos++; cr = false; continue; }
                        cr = false;
                        int end = chunk.IndexOfAny(Breaks, pos);
                        int count = (end == -1 ? size : end) - pos;
                        if (count + tail.Length > MaxChars) return "wide";
                        if (end < 0 && size > 0) { tail.Append(chunk, pos, count); break; }
                        string line;
                        if (tail.Length > 0)
                        {
                            line = tail.Append(chunk, pos, count).ToString();
                            tail.Clear();
                        }
                        else line = chunk.Substring(pos, count);
                        cr = end >= 0 && chunk[end] == '\r';
                        pos = end + 1;
                        if ((file.Lines++ & 255) == 0) token.ThrowIfCancellationRequested();
                        for (int k = 0; k < line.Length; k++)
                            if (line[k] < 32 && line[k] != '\t' && line[k] != '\f') return "binary";
                        if (pending != null) { pending.After = line; remaining -= line.Length; pending = null; }
                        int column = line.IndexOf(scan.Query, mode);
                        if (column >= 0)
                        {
                            file.Count++;
                            int cost = line.Length + (previous == null ? 0 : previous.Length);
                            // Reserve space for a maximum-sized following line before retaining this row.
                            if (scan.Hits.Count < MaxHits && remaining >= cost + MaxChars)
                            {
                                pending = new Match { Source = file, Line = file.Lines, Column = column,
                                    Before = previous, Text = line };
                                scan.Hits.Add(pending);
                                file.Kept++;
                                file.Marks.Add(file.Lines);
                                remaining -= cost;
                            }
                        }
                        previous = line;
                    }
                    if (size == 0) break;
                }
            }
            return "ok";
        }

        public static void Export(string path, Scan scan, bool zh)
        {
            Write(path, scan.Files.Select(f => f.Path), w => {
                w.WriteLine("LXLineShoal   " + (zh ? "搜索词" : "Query") + "   " + scan.Query);
                w.WriteLine((zh ? "区分大小写" : "Match case") + "   " +
                    (scan.Exact ? (zh ? "是" : "Yes") : (zh ? "否" : "No")));
                w.WriteLine((zh ? "已导出命中行" : "Matching lines exported") + "   " + scan.Hits.Count + " / " + scan.Total);
                if (scan.Limited) w.WriteLine(Labels.Get("limit", zh));
                foreach (var f in scan.Files)
                {
                    w.WriteLine();
                    w.WriteLine("=== " + f.Path);
                    w.WriteLine(f.Code == "ok" ? f.Charset + "   " + f.Kept + " / " + f.Count :
                        Labels.Get(f.Code, zh));
                    foreach (var hit in scan.Hits.Where(h => h.Source == f))
                    {
                        w.WriteLine((zh ? "第 " + hit.Line + " 行" : "Line " + hit.Line));
                        if (hit.Before != null) w.WriteLine("  " + hit.Before);
                        w.WriteLine("> " + hit.Text);
                        if (hit.After != null) w.WriteLine("  " + hit.After);
                    }
                }
            });
        }
    }
}
