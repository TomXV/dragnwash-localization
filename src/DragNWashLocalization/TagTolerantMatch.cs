using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace DragNWashLocalization
{
    // A second chance for text whose exact English has no row. The key is a hash
    // of the string exactly as TMP received it, tags and spaces included, so a
    // game update that only wraps a known label in markup - a button prompt
    // such as "<sprite name=\"A\"> Confirm", a font or colour tag around
    // "Back", a trailing space - turns every such row into a miss although the
    // words are the same. (The November 2026 maintenance update added button
    // prompts in menus and a new button font, which is this kind of change.)
    //
    // Only the plain words are looked up; the markup around them is kept as the
    // game wrote it, so the prompt icon and the font stay. Nothing here runs
    // when the exact row exists, so a translator can still give a tagged string
    // its own row and that row wins.
    internal static class TagTolerantMatch
    {
        // A TMP rich-text tag. Length-limited and single-line so a stray '<' in
        // ordinary text ("HP < 10") is left as text.
        private static readonly Regex Tag = new Regex(@"<[^<>\r\n]{1,160}>", RegexOptions.CultureInvariant);

        // source -> rebuilt translation, or null for "no match". Cleared whenever
        // the loaded translations change (TranslationStore.LoadLocale).
        private static readonly ConcurrentDictionary<string, string> Cache =
            new ConcurrentDictionary<string, string>(StringComparer.Ordinal);

        // Strings longer than this are dialogue, not UI labels; the exact row
        // or the line ID decides those.
        private const int MaxLength = 400;

        internal static void Clear()
        {
            Cache.Clear();
        }

        // lookup returns the translation of an exact English string, or null.
        internal static bool TryTranslate(string source, Func<string, string> lookup, out string result)
        {
            result = null;
            if (string.IsNullOrEmpty(source) || source.Length > MaxLength || lookup == null)
            {
                return false;
            }
            result = Cache.GetOrAdd(source, s => Rebuild(s, lookup));
            return result != null;
        }

        // Pure: the rebuilt string, or null when no part of it has a row.
        internal static string Rebuild(string source, Func<string, string> lookup)
        {
            List<Token> tokens = Tokenize(source);
            bool hasTag = false;
            foreach (Token t in tokens)
            {
                if (t.IsTag)
                {
                    hasTag = true;
                    break;
                }
            }

            int first = -1, last = -1;
            for (int i = 0; i < tokens.Count; i++)
            {
                if (!tokens[i].IsTag && tokens[i].Text.Trim().Length > 0)
                {
                    if (first < 0) first = i;
                    last = i;
                }
            }
            if (first < 0)
            {
                // Only tags and spaces: a sprite on its own, nothing to translate.
                return null;
            }

            if (!hasTag)
            {
                // Only surrounding whitespace differs from a row.
                string trimmed = source.Trim();
                if (trimmed.Length == source.Length)
                {
                    return null;
                }
                string t = Lookup(lookup, trimmed);
                return t == null ? null : Leading(source) + t + Trailing(source);
            }

            // Tags only around the words (prompt icon in front, font or colour
            // tag around them): translate the words as one piece.
            if (first == last)
            {
                string words = tokens[first].Text;
                string t = Lookup(lookup, words.Trim());
                if (t != null)
                {
                    var sb = new StringBuilder(source.Length + t.Length);
                    for (int i = 0; i < first; i++) sb.Append(tokens[i].Text);
                    sb.Append(Leading(words)).Append(t).Append(Trailing(words));
                    for (int i = first + 1; i < tokens.Count; i++) sb.Append(tokens[i].Text);
                    return sb.ToString();
                }
                return null;
            }

            // Tags in between: first the whole sentence with its inner tags
            // dropped ("Press <sprite=0> to confirm" has no row of its own, but
            // "<b>Save</b> and quit" may match "Save and quit"), keeping the
            // outer markup; then each run of words on its own.
            var inner = new StringBuilder();
            for (int i = first; i <= last; i++)
            {
                if (!tokens[i].IsTag) inner.Append(tokens[i].Text);
            }
            string innerTranslation = InnerTagsAreFormattingOnly(tokens, first, last)
                ? Lookup(lookup, Collapse(inner.ToString()))
                : null;
            if (innerTranslation != null)
            {
                // Outer markup is kept, except a tag whose partner was dropped
                // with the inner ones ("<b>" of "<b>Save</b> and quit").
                var innerNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var innerClosers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = first; i <= last; i++)
                {
                    if (!tokens[i].IsTag) continue;
                    string name = TagName(tokens[i].Text, out bool closing);
                    if (name == null) continue;
                    (closing ? innerClosers : innerNames).Add(name);
                }
                var sb = new StringBuilder(source.Length + innerTranslation.Length);
                for (int i = 0; i < first; i++)
                {
                    bool closing = false;
                    string name = tokens[i].IsTag ? TagName(tokens[i].Text, out closing) : null;
                    if (name != null && !closing && innerClosers.Contains(name)) continue;
                    sb.Append(tokens[i].Text);
                }
                sb.Append(Leading(tokens[first].Text)).Append(innerTranslation).Append(Trailing(tokens[last].Text));
                for (int i = last + 1; i < tokens.Count; i++)
                {
                    bool closing = false;
                    string name = tokens[i].IsTag ? TagName(tokens[i].Text, out closing) : null;
                    if (name != null && closing && innerNames.Contains(name)) continue;
                    sb.Append(tokens[i].Text);
                }
                return sb.ToString();
            }

            bool any = false;
            var parts = new StringBuilder(source.Length * 2);
            foreach (Token token in tokens)
            {
                if (token.IsTag)
                {
                    parts.Append(token.Text);
                    continue;
                }
                string words = token.Text.Trim();
                string t = words.Length > 0 ? Lookup(lookup, words) : null;
                if (t != null)
                {
                    any = true;
                    parts.Append(Leading(token.Text)).Append(t).Append(Trailing(token.Text));
                }
                else
                {
                    parts.Append(token.Text);
                }
            }
            return any ? parts.ToString() : null;
        }

        // Dropping a tag from the middle of a sentence is only safe when it
        // shows nothing itself. A sprite (a button icon) stands for a word, so a
        // sentence with one in the middle is translated run by run instead.
        private static bool InnerTagsAreFormattingOnly(List<Token> tokens, int first, int last)
        {
            for (int i = first; i <= last; i++)
            {
                if (tokens[i].IsTag && tokens[i].Text.StartsWith("<sprite", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
            return true;
        }

        // "b" for <b> and </b>, "color" for <color=#fff>; null for anything else.
        private static string TagName(string tag, out bool closing)
        {
            closing = tag.Length > 2 && tag[1] == '/';
            Match m = Regex.Match(tag, closing ? @"^</([A-Za-z][A-Za-z\-]*)" : @"^<([A-Za-z][A-Za-z\-]*)");
            return m.Success ? m.Groups[1].Value : null;
        }

        private static string Lookup(Func<string, string> lookup, string english)
        {
            if (english.Length == 0)
            {
                return null;
            }
            string t = lookup(english);
            return string.IsNullOrEmpty(t) ? null : t;
        }

        private static string Collapse(string text)
        {
            return Regex.Replace(text.Trim(), @"[ \t]{2,}", " ");
        }

        private static string Leading(string text)
        {
            int i = 0;
            while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
            return text.Substring(0, i);
        }

        private static string Trailing(string text)
        {
            int i = text.Length;
            while (i > 0 && char.IsWhiteSpace(text[i - 1])) i--;
            return i == 0 ? string.Empty : text.Substring(i);
        }

        private struct Token
        {
            public bool IsTag;
            public string Text;
        }

        private static List<Token> Tokenize(string source)
        {
            var tokens = new List<Token>();
            int at = 0;
            foreach (Match m in Tag.Matches(source))
            {
                if (m.Index > at)
                {
                    tokens.Add(new Token { IsTag = false, Text = source.Substring(at, m.Index - at) });
                }
                tokens.Add(new Token { IsTag = true, Text = m.Value });
                at = m.Index + m.Length;
            }
            if (at < source.Length)
            {
                tokens.Add(new Token { IsTag = false, Text = source.Substring(at) });
            }
            return tokens;
        }
    }
}
