using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Xml;
using Dynamo.Configuration;
using Dynamo.Engine;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using ICSharpCode.AvalonEdit.Rendering;

namespace Dynamo.Wpf.Views
{
    /// <summary>
    /// Help to create rules related to code highligh
    /// </summary>
    public static class CodeHighlightingRuleFactory
    {
        // These Regex's must match with the grammars in the DS ATG for digits
        // Refer to the 'number' and 'float' tokens in Start.atg
        //*******************************************************************************
        // number = digit {digit} .
        // float = digit {digit} '.' digit {digit} [('E' | 'e') ['+'|'-'] digit {digit}].
        //*******************************************************************************

        [StringSyntax("regex")]
        private const string digit = @"(-?\b\d+)";

        [StringSyntax("regex")]
        private const string floatingPoint = @"(\.[0-9]+)";

        [StringSyntax("regex")]
        private const string exponent = @"([eE][+-]?[0-9]+)";

        private const string numberWithExponent = digit + floatingPoint + exponent;
        private const string numberWithOptionalDecimal = digit + floatingPoint + "?";
        private const string finalRegex = numberWithExponent + "|" + numberWithOptionalDecimal;

        private static readonly Regex highlightRegex = new Regex(finalRegex, RegexOptions.Compiled);

        // The latest word list regexes, shared by all editors until the loaded libraries change.
        private static Regex classRegex;
        private static Regex methodRegex;

        /// <summary>
        /// Create hight lighting rule for number.
        /// </summary>
        /// <returns></returns>
        public static HighlightingRule CreateNumberHighlightingRule()
        {
            var digitRule = new HighlightingRule();

            Color color = (Color)ColorConverter.ConvertFromString("#6ac0e7");
            digitRule.Color = new HighlightingColor()
            {
                Foreground = new CustomizedBrush(color)
            };
            digitRule.Regex = highlightRegex;

            return digitRule;
        }

        /// <summary>
        /// Create hight lighting rule for class.
        /// </summary>
        /// <param name="engineController"></param>
        /// <returns></returns>
        public static HighlightingRule CreateClassHighlightRule(EngineController engineController)
        {
            var wordList = engineController.CodeCompletionServices.GetClasses();
            if (!wordList.Any()) return null;

            Color color = (Color)ColorConverter.ConvertFromString("#b7d78c");
            var classHighlightRule = new HighlightingRule
            {
                Color = new HighlightingColor()
                {
                    Foreground = new CodeHighlightingRuleFactory.CustomizedBrush(color)
                }
            };

            classHighlightRule.Regex = GetWordListRegex(wordList, ref classRegex);

            return classHighlightRule;
        }

        /// <summary>
        /// Create hight lighting rule for method.
        /// </summary>
        /// <returns></returns>
        public static HighlightingRule CreateMethodHighlightRule(EngineController engineController)
        {
            var wordList = engineController.CodeCompletionServices.GetGlobals();
            if (!wordList.Any()) return null;

            Color color = (Color)ColorConverter.ConvertFromString("#84d7ce");
            var methodHighlightRule = new HighlightingRule
            {
                Color = new HighlightingColor()
                {
                    Foreground = new CodeHighlightingRuleFactory.CustomizedBrush(color)
                }
            };

            methodHighlightRule.Regex = GetWordListRegex(wordList, ref methodRegex);

            return methodHighlightRule;
        }

        /// <summary>
        /// Returns a regex that matches any of the given words, reusing the cached one if the words are unchanged.
        /// </summary>
        private static Regex GetWordListRegex(IEnumerable<string> wordList, ref Regex cachedRegex)
        {
            var pattern = string.Format(@"\b({0})\b", string.Join("|", wordList.Distinct()));
            var regex = cachedRegex;
            if (regex?.ToString() != pattern)
            {
                // Not RegexOptions.Compiled: with over a thousand words it is slower both to build and to match.
                regex = new Regex(pattern);
                cachedRegex = regex;
            }

            return regex;
        }


        // Refer to link: 
        // http://stackoverflow.com/questions/11806764/adding-syntax-highlighting-rules-to-avalonedit-programmatically
        internal sealed class CustomizedBrush : HighlightingBrush
        {
            private readonly SolidColorBrush brush;
            public CustomizedBrush(Color color)
            {
                brush = CreateFrozenBrush(color);
            }

            public override Brush GetBrush(ITextRunConstructionContext context)
            {
                return brush;
            }

            public override string ToString()
            {
                return brush.ToString();
            }

            private static SolidColorBrush CreateFrozenBrush(Color color)
            {
                SolidColorBrush brush = new SolidColorBrush(color);
                brush.Freeze();
                return brush;
            }
        }

        public static void CreateHighlightingRules(ICSharpCode.AvalonEdit.TextEditor editor, EngineController controller)
        {
            using var stream = typeof(CodeHighlightingRuleFactory).Assembly.GetManifestResourceStream(
                       "Dynamo.Wpf.UI.Resources." + Configurations.HighlightingFile);

            // Hyperlink color
            editor.TextArea.TextView.LinkTextForegroundBrush =
                new SolidColorBrush(Color.FromArgb(255, 106, 192, 231));

            editor.SyntaxHighlighting = HighlightingLoader.Load(
                new XmlTextReader(stream), HighlightingManager.Instance);

            AddCommonHighlighingRules(editor, controller);
        }

        // Assigning custom highlighting rules moved to a separate method
        // So we can reuse for both design script and python script
        // Allows each individual eidtor to have their own set of rules, and aligns the common ones
        internal static void AddCommonHighlighingRules(TextEditor editor, EngineController controller)
        {
            // Highlighting Digits
            var rules = editor.SyntaxHighlighting.MainRuleSet.Rules;

            rules.Add(CodeHighlightingRuleFactory.CreateNumberHighlightingRule());

            var classRule = CodeHighlightingRuleFactory.CreateClassHighlightRule(controller);
            if (classRule != null) rules.Add(classRule);

            var methodRule = CodeHighlightingRuleFactory.CreateMethodHighlightRule(controller);
            if (methodRule != null) rules.Add(methodRule);
        }
    }
}
