using System.Collections.Generic;
using Xunit;

namespace DragNWashLocalization.Tests
{
    /// <summary>
    /// <para>
    /// Tests for <see cref="TagTolerantMatch"/>: text whose exact string has no
    /// row, but whose words do once markup and spaces are set aside.
    /// </para>
    /// <para>
    /// <see cref="TagTolerantMatch"/> のテスト。完全一致の行はないが、
    /// タグと空白を除いた言葉には行がある文字列。
    /// </para>
    /// </summary>
    public class TagTolerantMatchTests
    {
        private static readonly Dictionary<string, string> Rows = new Dictionary<string, string>
        {
            { "Confirm", "決定" },
            { "Back", "戻る" },
            { "Save and quit", "セーブして終了" },
            { "Press", "押す" },
            { "to confirm", "で決定" },
            { "Options", "設定" },
        };

        private static string Rebuild(string source)
        {
            return TagTolerantMatch.Rebuild(source, s => Rows.TryGetValue(s, out string t) ? t : null);
        }

        /// <summary>
        /// <para>The words are translated and the markup around them is kept as the game wrote it.</para>
        /// <para>言葉を訳し、まわりのタグはゲームが書いたまま残す。</para>
        /// </summary>
        /// <param name="source">The text as TMP received it.</param>
        /// <param name="expected">What is shown instead.</param>
        [Theory]
        [InlineData("<sprite name=\"A\"> Confirm", "<sprite name=\"A\"> 決定")]
        [InlineData("<font=\"Hand\">Back</font>", "<font=\"Hand\">戻る</font>")]
        [InlineData("Options ", "設定 ")]
        [InlineData("<b>Save</b> and quit", "セーブして終了")]
        [InlineData("<color=#fff><b>Save</b> and quit</color>", "<color=#fff>セーブして終了</color>")]
        [InlineData("Press <sprite=0> to confirm", "押す <sprite=0> で決定")]
        public void TranslatesTheWordsAndKeepsTheMarkup(string source, string expected)
        {
            Assert.Equal(expected, Rebuild(source));
        }

        /// <summary>
        /// <para>Nothing is made up: no row for the words, no tags or spaces to set aside, or no words at all.</para>
        /// <para>言葉に行がない、除くタグや空白がない、言葉がない場合は何もしない。</para>
        /// </summary>
        /// <param name="source">The text as TMP received it.</param>
        [Theory]
        [InlineData("<sprite=3>")]
        [InlineData("Unknown label")]
        [InlineData("Options")]
        [InlineData("HP < 10")]
        [InlineData("<sprite=1> Unknown")]
        public void LeavesEverythingElseAlone(string source)
        {
            Assert.Null(Rebuild(source));
        }
    }
}
