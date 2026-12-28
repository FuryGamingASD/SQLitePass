using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.XPath;
using System.Xml.Xsl;

namespace SQLitePass.Core.Services;

// Only the documented KeePass functions are available. No external documents or variables are resolved.
internal sealed class EntryXPathContext : XsltContext
{
    private const string KeePassNamespace = "urn:sqlitepass:keepass:xpath";

    public EntryXPathContext() : base(new NameTable()) => AddNamespace("kp", KeePassNamespace);
    public override bool Whitespace => true;
    public override bool PreserveWhitespace(XPathNavigator node) => true;
    public override int CompareDocument(string baseUri, string nextbaseUri) => string.CompareOrdinal(baseUri, nextbaseUri);
    public override IXsltContextVariable ResolveVariable(string prefix, string name) =>
        throw new XPathException("XPath variables are not supported.");
    public override IXsltContextFunction ResolveFunction(string prefix, string name, XPathResultType[] argTypes)
    {
        if (LookupNamespace(prefix) != KeePassNamespace || prefix != "kp")
            throw new XPathException("Unsupported XPath function.");
        return name switch
        {
            "matches" when argTypes.Length is 2 or 3 => new MatchesFunction(argTypes.Length),
            "string-compare" when argTypes.Length is >= 2 and <= 4 => new CompareFunction(argTypes.Length),
            _ => throw new XPathException("Unsupported KeePass XPath function or argument count.")
        };
    }

    private abstract class StringFunction(int count, XPathResultType result) : IXsltContextFunction
    {
        public int Minargs => count;
        public int Maxargs => count;
        public XPathResultType ReturnType => result;
        public XPathResultType[] ArgTypes => Enumerable.Repeat(XPathResultType.String, count).ToArray();
        public abstract object Invoke(XsltContext xsltContext, object[] args, XPathNavigator docContext);

        protected static string Read(object[] args, int index)
        {
            object? argument = index < args.Length ? args[index] : null;
            string value = argument switch
            {
                null => string.Empty,
                string text => text,
                XPathNodeIterator nodes => FirstNodeValue(nodes),
                XPathNavigator node => node.Value,
                bool boolean => boolean ? "true" : "false",
                double number => XmlConvert.ToString(number),
                _ => throw new ArgumentException("Unsupported XPath argument type.")
            };
            if (value.Length > 1_048_576) throw new ArgumentException("XPath function input exceeds the limit.");
            return value;
        }

        private static string FirstNodeValue(XPathNodeIterator nodes)
        {
            var copy = nodes.Clone();
            return copy.MoveNext() ? copy.Current?.Value ?? string.Empty : string.Empty;
        }
    }

    private sealed class MatchesFunction(int count) : StringFunction(count, XPathResultType.Boolean)
    {
        private string? _pattern, _flags;
        private Regex? _regex;

        public override object Invoke(XsltContext xsltContext, object[] args, XPathNavigator docContext)
        {
            string input = Read(args, 0), pattern = Read(args, 1), flags = Read(args, 2);
            if (pattern.Length > 4096 || flags.Length > 5 || flags.Any(c => !"smixq".Contains(c)))
                throw new ArgumentException("Invalid KeePass XPath regular expression options.");
            if (_regex == null || pattern != _pattern || flags != _flags)
            {
                RegexOptions options = RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;
                if (flags.Contains('s')) options |= RegexOptions.Singleline;
                if (flags.Contains('m')) options |= RegexOptions.Multiline;
                if (flags.Contains('i')) options |= RegexOptions.IgnoreCase;
                if (flags.Contains('x')) options |= RegexOptions.IgnorePatternWhitespace;
                string effective = flags.Contains('q') ? Regex.Escape(pattern) : pattern;
                try { _regex = new Regex(effective, options, TimeSpan.FromMilliseconds(200)); }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
                { throw new ArgumentException("Invalid or unsupported XPath regular expression."); }
                _pattern = pattern;
                _flags = flags;
            }
            try { return _regex.IsMatch(input); }
            catch (RegexMatchTimeoutException ex) { throw new ArgumentException("XPath regular expression timed out.", ex); }
        }
    }

    private sealed class CompareFunction(int count) : StringFunction(count, XPathResultType.Number)
    {
        public override object Invoke(XsltContext xsltContext, object[] args, XPathNavigator docContext)
        {
            string left = Read(args, 0), right = Read(args, 1), language = Read(args, 2), flags = Read(args, 3);
            if (flags.Length > 2 || flags.Any(c => c is not ('u' or 'i')))
                throw new ArgumentException("Invalid KeePass XPath comparison options.");
            CultureInfo culture;
            try { culture = language.Length == 0 ? CultureInfo.CurrentCulture : CultureInfo.GetCultureInfo(language); }
            catch (CultureNotFoundException ex) { throw new ArgumentException("Invalid XPath comparison language.", ex); }
            var comparison = culture.CompareInfo;
            bool ignoreCase = flags.Contains('i');
            int result = comparison.Compare(left, right, ignoreCase ? CompareOptions.IgnoreCase : CompareOptions.None);
            if (!ignoreCase && flags.Contains('u') &&
                comparison.Compare(left, right, CompareOptions.IgnoreCase) == 0 &&
                comparison.Compare("a", "A", CompareOptions.None) < 0)
                result = -result;
            return (double)Math.Sign(result);
        }
    }
}
