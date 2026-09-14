using System;
using System.Collections.Generic;

namespace ResticDrop.Services
{
    /// <summary>One line of a compared file, with how it differs.</summary>
    public class DiffLine
    {
        public string Text { get; set; }
        public string Number { get; set; }

        /// <summary>Same, Added, Removed or Blank.</summary>
        public string State { get; set; }
    }

    /// <summary>
    /// Line by line comparison of two texts.
    ///
    /// The common subsequence is found with the standard dynamic programming
    /// table. Both sides come back padded to the same length, so two lists sit
    /// side by side with matching lines on the same row.
    /// </summary>
    public static class TextDiff
    {
        /// <summary>Above this many lines the table costs more memory than the comparison is worth.</summary>
        public const int MaxLines = 2500;

        public static bool TooLong(string left, string right)
        {
            return Split(left).Length > MaxLines || Split(right).Length > MaxLines;
        }

        public static string[] Split(string text)
        {
            return (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        }

        public static void Compare(string leftText, string rightText,
                                   out List<DiffLine> left, out List<DiffLine> right)
        {
            var a = Split(leftText);
            var b = Split(rightText);

            left = new List<DiffLine>();
            right = new List<DiffLine>();

            var table = Table(a, b);
            int i = 0, j = 0;
            int lineA = 1, lineB = 1;

            while (i < a.Length && j < b.Length)
            {
                if (a[i] == b[j])
                {
                    left.Add(Line(a[i], lineA++, "Same"));
                    right.Add(Line(b[j], lineB++, "Same"));
                    i++; j++;
                }
                else if (table[i + 1, j] >= table[i, j + 1])
                {
                    left.Add(Line(a[i], lineA++, "Removed"));
                    right.Add(Line("", 0, "Blank"));
                    i++;
                }
                else
                {
                    left.Add(Line("", 0, "Blank"));
                    right.Add(Line(b[j], lineB++, "Added"));
                    j++;
                }
            }

            while (i < a.Length)
            {
                left.Add(Line(a[i++], lineA++, "Removed"));
                right.Add(Line("", 0, "Blank"));
            }
            while (j < b.Length)
            {
                left.Add(Line("", 0, "Blank"));
                right.Add(Line(b[j++], lineB++, "Added"));
            }
        }

        public static List<DiffLine> Plain(string text)
        {
            var lines = new List<DiffLine>();
            var split = Split(text);
            for (var i = 0; i < split.Length; i++) lines.Add(Line(split[i], i + 1, "Same"));
            return lines;
        }

        private static DiffLine Line(string text, int number, string state)
        {
            return new DiffLine
            {
                Text = text,
                Number = number > 0 ? number.ToString() : "",
                State = state
            };
        }

        private static int[,] Table(string[] a, string[] b)
        {
            var table = new int[a.Length + 1, b.Length + 1];
            for (var i = a.Length - 1; i >= 0; i--)
            {
                for (var j = b.Length - 1; j >= 0; j--)
                {
                    table[i, j] = a[i] == b[j]
                        ? table[i + 1, j + 1] + 1
                        : Math.Max(table[i + 1, j], table[i, j + 1]);
                }
            }
            return table;
        }
    }
}
