// Ported from vscode (src/vs/editor/standalone/common/monarch/monarchCompile.ts, commit b57d5c9e), MIT license.
//
// Differences:
// - The definition is a typed MonarchLanguage (MonarchTypes.cs), so most of upstream's type checks of the JSON are
//   done by the types; the checks that remain (an undefined state or attribute, a bad bracket) throw as upstream.
// - compileRegExp translates the JavaScript source with JsRegex.TranslateMonarch and builds a .NET Regex with
//   RegexOptions.ECMAScript (\d, \w, \b ASCII-only, as in JavaScript without u) and IgnoreCase for the i flag. The
//   compiled expressions of a definition are cached by source and flags in the lexer, so a pattern used by many rules
//   is built once.
// - The lexer matches a rule's ^(?:...) at the position in the line with Regex.Match(line, position, length), whose
//   input is that slice only: ^ anchors at the position and what is before it is invisible to \b and lookbehinds, as
//   upstream's match on line.substr(position), without copying the rest of the line.
// - Unmatched capture groups are empty strings in the matches array (upstream: undefined, which the lexer treats as
//   empty where it reads them).

using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace TKCode.Arc.Editor.Standalone.Monarch;

/// <summary>Compiles a Monarch language definition into a checked lexer.</summary>
internal static class MonarchCompile
{
    private delegate bool SpanPredicate(ReadOnlySpan<char> value);

    private static readonly Regex s_attributeReference = new(@"@(\w+)", RegexOptions.CultureInvariant);
    private static readonly Regex s_stateReference = new(@"\$[sS](\d\d?)", RegexOptions.CultureInvariant);
    private static readonly Regex s_guardKey = new(@"^\$(([sS]?)(\d\d?)|#)(.*)$", RegexOptions.CultureInvariant | RegexOptions.Singleline);
    private static readonly Regex s_guardOperator = new(@"^(@|!@|~|!~|==|!=)(.*)$", RegexOptions.CultureInvariant | RegexOptions.Singleline);
    private static readonly Regex s_word = new(@"^\w*$", RegexOptions.CultureInvariant | RegexOptions.ECMAScript);
    private static readonly Regex s_words = new(@"^(\w|\|)*$", RegexOptions.CultureInvariant | RegexOptions.ECMAScript);
    private static readonly Regex s_nextSpecial = new(@"^(@pop|@push|@popall)$", RegexOptions.CultureInvariant);

    private static (Func<string, bool> StringMatcher, SpanPredicate SpanMatcher) CreateKeywordMatcher(IReadOnlyList<string> arr, bool caseInsensitive)
    {
        var comparer = caseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var set = arr.ToFrozenSet(comparer);
#if NET9_0_OR_GREATER
        var lookup = set.GetAlternateLookup<ReadOnlySpan<char>>();
        return (set.Contains, span => lookup.Contains(span));
#else
        return (set.Contains, span => set.Contains(span.ToString()));
#endif
    }

    // Lexer helpers

    /// <summary>Expands <c>@\w+</c> attribute references and unescapes <c>@@</c>.</summary>
    internal static string ExpandAttributes(CompiledLexer lexer, string str)
    {
        // @@ must be interpreted as a literal @, so we replace all occurences of @@ with a placeholder character
        str = str.Replace("@@", "\x01", StringComparison.Ordinal);

        var n = 0;
        bool hadExpansion;
        do
        {
            hadExpansion = false;
            var current = str;
            str = s_attributeReference.Replace(str, m =>
            {
                hadExpansion = true;
                var attr = m.Groups[1].Value;
                string sub;
                var value = lexer.Attributes[attr];
                if (lexer.GetStringAttribute(attr) is { } text)
                {
                    sub = text;
                }
                else if (value is { Kind: MonarchValueKind.RegExp })
                {
                    sub = value.Text!;
                }
                else if (value is null)
                {
                    throw MonarchCommon.CreateError(lexer, "language definition does not contain attribute '" + attr + "', used at: " + current);
                }
                else
                {
                    throw MonarchCommon.CreateError(lexer, "attribute reference '" + attr + "' must be a string, used at: " + current);
                }

                return MonarchCommon.Empty(sub) ? string.Empty : "(?:" + sub + ")";
            });
            n++;
        }
        while (hadExpansion && n < 5);

        // handle escaped @@
        return str.Replace('\x01', '@');
    }

    internal static (Regex? Regex, Func<string, Regex>? Dynamic) CompileRegExp(CompiledLexer lexer, string str, bool handleSn, bool compile = true)
    {
        str = ExpandAttributes(lexer, str);

        // handle $Sn (thread-safe bounded cache so compiled lexers can be shared across editors without unbounded growth)
        if (handleSn && s_stateReference.IsMatch(str))
        {
            const int MaxDynamicRegexCache = 128;
            var cache = new ConcurrentDictionary<string, Regex>(StringComparer.Ordinal);
            var cacheCount = 0;
            var pattern = str;
            return (null, state =>
            {
                if (cache.TryGetValue(state, out var existing))
                {
                    return existing;
                }
                var compiled = CreateRegex(lexer, MonarchCommon.SubstituteMatchesRe(lexer, pattern, state), cache: false, compile: compile);
                if (Volatile.Read(ref cacheCount) < MaxDynamicRegexCache)
                {
                    if (cache.TryAdd(state, compiled))
                    {
                        Interlocked.Increment(ref cacheCount);
                        return compiled;
                    }
                    if (cache.TryGetValue(state, out var raced))
                    {
                        return raced;
                    }
                }
                return compiled;
            });
        }

        return (CreateRegex(lexer, str, cache: true, compile: compile), null);
    }

    private static Regex CreateRegex(CompiledLexer lexer, string source, bool cache, bool compile = true)
    {
        if (cache && lexer.RegexCache.TryGetValue(source, out var cached))
        {
            return cached;
        }

        var options = RegexOptions.ECMAScript | RegexOptions.CultureInvariant;
        if (compile && RuntimeFeature.IsDynamicCodeCompiled)
        {
            options |= RegexOptions.Compiled;
        }

        if (lexer.IgnoreCase)
        {
            options |= RegexOptions.IgnoreCase;
        }

        Regex regex;
        try
        {
            var translated = Model.JsRegex.TranslateMonarch(source, lexer.Unicode);
            regex = new Regex(translated, options, Model.JsRegex.MatchTimeout);
        }
        catch (ArgumentException e)
        {
            throw MonarchCommon.CreateError(lexer, "invalid regular expression /" + source + "/: " + e.Message);
        }

        if (cache)
        {
            lexer.RegexCache[source] = regex;
        }

        return regex;
    }

    /// <summary>Upstream's regex.test for a guard: the whole string matched by an anchored, non-sticky expression.</summary>
    private static bool Test(Regex regex, string s) => regex.IsMatch(s);

    // Compiles guard functions for case matches.

    private static string? SelectScrutinee(string id, string[] matches, string state, int num)
    {
        if (num < 0)
        {
            return id;
        }

        if (num < matches.Length)
        {
            return matches[num];
        }

        if (num >= 100)
        {
            num -= 100;
            var parts = MonarchCommon.SplitState(state);
            if (num < parts.Length)
            {
                return parts[num];
            }
        }

        return null;
    }

    private delegate bool SpanBranchTest(ReadOnlySpan<char> id, string state, bool eos);

    private sealed record Branch(
        string Name,
        CompiledAction Value,
        Func<string, string[], string, bool, bool>? Test,
        SpanBranchTest? SpanTest,
        bool IsAlwaysMatch = false);

    private static Branch CreateGuard(CompiledLexer lexer, string ruleName, string tkey, CompiledAction val)
    {
        // get the scrutinee and pattern
        var scrut = -1; // -1: $!, 0-99: $n, 100+n: $Sn
        var oppat = tkey;
        var matches = s_guardKey.Match(tkey);
        if (matches.Success)
        {
            if (matches.Groups[3].Success && matches.Groups[3].Value.Length > 0)
            {
                // if digits
                scrut = int.Parse(matches.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture);
                if (matches.Groups[2].Value.Length > 0)
                {
                    scrut += 100; // if [sS] present
                }
            }

            oppat = matches.Groups[4].Value;
        }

        // get operator
        var op = "~";
        var pat = oppat;
        if (string.IsNullOrEmpty(oppat))
        {
            op = "!=";
            pat = string.Empty;
        }
        else if (s_word.IsMatch(pat))
        {
            // just a word
            op = "==";
        }
        else
        {
            var opMatch = s_guardOperator.Match(oppat);
            if (opMatch.Success)
            {
                op = opMatch.Groups[1].Value;
                pat = opMatch.Groups[2].Value;
            }
        }

        // set the tester function
        Func<string, string, string[], string, bool, bool> tester;
        SpanPredicate? spanTester = null;

        // special case a regexp that matches just words
        if ((op == "~" || op == "!~") && s_words.IsMatch(pat))
        {
            var (inWords, inWordsSpan) = CreateKeywordMatcher(pat.Split('|'), lexer.IgnoreCase);
            var expect = op == "~";
            tester = (s, _, _, _, _) => expect ? inWords(s) : !inWords(s);
            spanTester = span => expect ? inWordsSpan(span) : !inWordsSpan(span);
        }
        else if (op == "@" || op == "!@")
        {
            var words = lexer.Attributes[pat];
            if (words is null)
            {
                throw MonarchCommon.CreateError(lexer, "the @ match target '" + pat + "' is not defined, in rule: " + ruleName);
            }

            if (words.Kind != MonarchValueKind.StringArray)
            {
                throw MonarchCommon.CreateError(lexer, "the @ match target '" + pat + "' must be an array of strings, in rule: " + ruleName);
            }

            var (inWords, inWordsSpan) = CreateKeywordMatcher(words.Words!, lexer.IgnoreCase);
            var expect = op == "@";
            tester = (s, _, _, _, _) => expect ? inWords(s) : !inWords(s);
            spanTester = span => expect ? inWordsSpan(span) : !inWordsSpan(span);
        }
        else if (op == "~" || op == "!~")
        {
            if (pat.IndexOf('$') < 0)
            {
                // precompile regular expression
                var re = CompileRegExp(lexer, "^" + pat + "$", false).Regex!;
                var expect = op == "~";
                tester = (s, _, _, _, _) => expect ? Test(re, s) : !Test(re, s);
                spanTester = span => expect ? re.IsMatch(span) : !re.IsMatch(span);
            }
            else
            {
                tester = (s, id, matchesArr, state, _) =>
                {
                    var re = CompileRegExp(lexer, "^" + MonarchCommon.SubstituteMatches(lexer, pat, id, matchesArr, state) + "$", false).Regex!;
                    return Test(re, s);
                };
            }
        }
        else
        {
            // if (op==='==' || op==='!=')
            var patx = MonarchCommon.FixCase(lexer, pat);
            if (pat.IndexOf('$') < 0)
            {
                var expect = op == "==";
                var comparison = lexer.IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                tester = (s, _, _, _, _) => expect ? string.Equals(s, patx, comparison) : !string.Equals(s, patx, comparison);
                spanTester = span => expect ? span.Equals(patx, comparison) : !span.Equals(patx, comparison);
            }
            else
            {
                tester = (s, id, matchesArr, state, _) =>
                {
                    var patexp = MonarchCommon.SubstituteMatches(lexer, patx, id, matchesArr, state);
                    return op == "==" ? s == patexp : s != patexp;
                };
            }
        }

        // return the branch object
        if (scrut == -1 || scrut == 0)
        {
            SpanBranchTest? spanBranch = spanTester is { } st ? (span, _, _) => st(span) : null;
            return new Branch(tkey, val, (id, matchesArr, state, eos) => tester(id, id, matchesArr, state, eos), spanBranch);
        }

        if (scrut >= 100 && spanTester is { } stateSpanTester)
        {
            var statePartIndex = scrut - 100;
            return new Branch(
                tkey,
                val,
                (id, matchesArr, state, eos) =>
                {
                    var scrutinee = SelectScrutinee(id, matchesArr, state, scrut);
                    return tester(string.IsNullOrEmpty(scrutinee) ? string.Empty : scrutinee, id, matchesArr, state, eos);
                },
                (_, state, _) => stateSpanTester(MonarchCommon.GetStatePartSpan(state, statePartIndex)));
        }

        return new Branch(tkey, val, (id, matchesArr, state, eos) =>
        {
            var scrutinee = SelectScrutinee(id, matchesArr, state, scrut);
            return tester(string.IsNullOrEmpty(scrutinee) ? string.Empty : scrutinee, id, matchesArr, state, eos);
        }, null);
    }

    private static string? ResolveStaticToken(CompiledLexer lexer, string token)
    {
        if (token == "@rematch" || token.StartsWith("@brackets", StringComparison.Ordinal))
        {
            return null;
        }

        return token.Length == 0 ? string.Empty : MonarchCommon.Sanitize(token + lexer.TokenPostfix);
    }

    /// <summary>
    /// Builds a cached zero-allocation resolver for token templates containing only a single <c>$0</c> or <c>$#</c>
    /// (for example C#'s <c>keyword.$0</c>). Returns null for templates referencing capture groups or state parts.
    /// </summary>
    private static MonarchSpanTokenResolver? TryCreateSimpleTokenResolver(CompiledLexer lexer, string tokenTemplate)
    {
        if (tokenTemplate.StartsWith("@brackets", StringComparison.Ordinal) || tokenTemplate == "@rematch")
        {
            return null;
        }

        var firstDollar = tokenTemplate.IndexOf('$');
        if (firstDollar < 0 || firstDollar + 1 >= tokenTemplate.Length)
        {
            return null;
        }

        // Only a single $0 or $# substitution with no other '$' anywhere in the template.
        var marker = tokenTemplate[firstDollar + 1];
        if (marker is not ('0' or '#'))
        {
            return null;
        }

        var afterMarker = firstDollar + 2;
        if (marker == '0' && afterMarker < tokenTemplate.Length && char.IsAsciiDigit(tokenTemplate[afterMarker]))
        {
            // $01 etc. — keep general path
            return null;
        }

        if (tokenTemplate.IndexOf('$', afterMarker) >= 0)
        {
            return null;
        }

        var prefix = tokenTemplate[..firstDollar];
        var suffix = tokenTemplate[afterMarker..] + lexer.TokenPostfix;
        var ignoreCase = lexer.IgnoreCase;
        var comparer = ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var emptyResolved = MonarchCommon.Sanitize(prefix + suffix);
        var snapshot = new Dictionary<string, string>(comparer);
        var gate = new SyncLock();

        return matched =>
        {
            if (matched.IsEmpty)
            {
                return emptyResolved;
            }

            // Lock-free read against immutable published snapshot (copy-on-write on cache miss, bounded to 1024 entries).
            var current = Volatile.Read(ref snapshot);
#if NET9_0_OR_GREATER
            if (current.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(matched, out var cached))
            {
                return cached;
            }
#else
            var keyLookup = matched.ToString();
            if (current.TryGetValue(keyLookup, out var cached))
            {
                return cached;
            }
#endif

            lock (gate)
            {
#if NET9_0_OR_GREATER
                if (snapshot.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(matched, out cached))
                {
                    return cached;
                }

                var key = matched.ToString();
#else
                if (snapshot.TryGetValue(keyLookup, out cached))
                {
                    return cached;
                }

                var key = keyLookup;
#endif
                var middle = ignoreCase ? key.ToLowerInvariant() : key;
                var resolved = MonarchCommon.Sanitize(prefix + middle + suffix);
                // Keep bounded for arbitrary identifiers if ever used outside keyword guards.
                if (snapshot.Count < 1024)
                {
                    var next = new Dictionary<string, string>(snapshot, comparer)
                    {
                        [key] = resolved,
                    };
                    Volatile.Write(ref snapshot, next);
                }

                return resolved;
            }
        };
    }

    /// <summary>Compiles an action: i.e. optimize regular expressions and case matches and do many sanity checks.</summary>
    private static CompiledAction CompileAction(CompiledLexer lexer, string ruleName, MonarchAction? action)
    {
        if (action is null)
        {
            return new CompiledAction { Token = string.Empty, ResolvedToken = string.Empty };
        }

        if (action.IsString)
        {
            var text = action.Text!;
            return CompiledAction.FromString(text, ResolveStaticToken(lexer, text)); // { token: action }
        }

        if (action.Token is not null)
        {
            // only copy specific typed fields (only happens once during compile Lexer)
            var bracket = MonarchBracket.None;
            if (action.Bracket is { } bracketText)
            {
                bracket = bracketText switch
                {
                    "@open" => MonarchBracket.Open,
                    "@close" => MonarchBracket.Close,
                    _ => throw MonarchCommon.CreateError(lexer, "a 'bracket' attribute must be either '@open' or '@close', in rule: " + ruleName),
                };
            }

            string? next = null;
            if (!string.IsNullOrEmpty(action.Next))
            {
                next = action.Next;
                if (!s_nextSpecial.IsMatch(next))
                {
                    if (next[0] == '@')
                    {
                        next = next[1..]; // peel off starting @ sign
                    }

                    if (next.IndexOf('$') < 0)
                    {
                        // no dollar substitution, we can check if the state exists
                        if (!MonarchCommon.StateExists(lexer, MonarchCommon.SubstituteMatches(lexer, next, string.Empty, [], string.Empty)))
                        {
                            throw MonarchCommon.CreateError(lexer, "the next state '" + action.Next + "' is not defined in rule: " + ruleName);
                        }
                    }
                }
            }

            if (action.NextEmbedded is not null)
            {
                lexer.UsesEmbedded = true;
            }

            var tokenSubst = action.Token.IndexOf('$') >= 0;
            var spanTokenResolver = tokenSubst ? TryCreateSimpleTokenResolver(lexer, action.Token) : null;
            var needsMatches = (tokenSubst && spanTokenResolver is null)
                || (next is not null && next.IndexOf('$') >= 0)
                || (action.SwitchTo is not null && action.SwitchTo.IndexOf('$') >= 0)
                || (action.NextEmbedded is not null && action.NextEmbedded.IndexOf('$') >= 0)
                || (action.Log is not null && action.Log.IndexOf('$') >= 0);

            return new CompiledAction
            {
                Token = action.Token,
                TokenSubst = tokenSubst,
                ResolvedToken = tokenSubst ? null : ResolveStaticToken(lexer, action.Token),
                SpanTokenResolver = spanTokenResolver,
                NeedsMatches = needsMatches,
                Bracket = bracket,
                Next = next,
                GoBack = action.GoBack,
                SwitchTo = action.SwitchTo,
                Log = action.Log,
                NextEmbedded = action.NextEmbedded,
            };
        }

        if (action.Array is { } array)
        {
            var results = new CompiledAction[array.Count];
            var allChildrenSpanSafe = true;
            for (var i = 0; i < array.Count; i++)
            {
                results[i] = CompileAction(lexer, ruleName, array[i]);
                if (results[i].NeedsMatches)
                {
                    allChildrenSpanSafe = false;
                }
            }

            return new CompiledAction { Group = results, NeedsMatches = true, GroupUsesSpan = allChildrenSpanSafe };
        }

        if (action.Cases is { } actionCases)
        {
            // build an array of test cases
            var cases = new List<Branch>();

            var hasEmbeddedEndInCases = false;
            var canUseSpan = true;
            // for each case, push a test function and result value
            foreach (var (tkey, value) in actionCases)
            {
                var val = CompileAction(lexer, ruleName, value);

                // what kind of case
                Branch branch;
                if (tkey is "@default" or "@" or "")
                {
                    branch = new Branch(tkey, val, null, null, IsAlwaysMatch: true);
                }
                else if (tkey == "@eos")
                {
                    branch = new Branch(tkey, val, static (_, _, _, eos) => eos, static (_, _, eos) => eos);
                }
                else
                {
                    branch = CreateGuard(lexer, ruleName, tkey, val); // call separate function to avoid local variable capture
                }

                cases.Add(branch);
                if ((!branch.IsAlwaysMatch && branch.SpanTest is null) || val.NeedsMatches)
                {
                    canUseSpan = false;
                }

                if (!hasEmbeddedEndInCases)
                {
                    hasEmbeddedEndInCases = !val.IsString && (val.HasEmbeddedEndInCases || val.NextEmbedded is "@pop" or "@popall");
                }
            }

            // create a matching function
            var branchArray = cases.ToArray();
            var def = CompiledAction.FromString(lexer.DefaultToken, ResolveStaticToken(lexer, lexer.DefaultToken));
            MonarchSpanCaseTest? spanTest = canUseSpan
                ? (span, state, eos) =>
                {
                    for (var i = 0; i < branchArray.Length; i++)
                    {
                        var c = branchArray[i];
                        if (c.IsAlwaysMatch || c.SpanTest!(span, state, eos))
                        {
                            return c.Value;
                        }
                    }

                    return def;
                }
                : null;

            return new CompiledAction
            {
                HasEmbeddedEndInCases = hasEmbeddedEndInCases,
                NeedsMatches = !canUseSpan,
                SpanTest = spanTest,
                Test = (id, matches, state, eos) =>
                {
                    for (var i = 0; i < branchArray.Length; i++)
                    {
                        var c = branchArray[i];
                        var didmatch = c.Test is null || c.Test(id, matches, state, eos);
                        if (didmatch)
                        {
                            return c.Value;
                        }
                    }

                    return def;
                },
            };
        }

        throw MonarchCommon.CreateError(lexer, "an action must be a string, an object with a 'token' or 'cases' attribute, or an array of actions; in rule: " + ruleName);
    }

    /// <summary>Monarch's Rule.setRegex.</summary>
    private static void SetRegex(CompiledLexer lexer, CompiledRule rule, string sregex)
    {
        rule.MatchOnlyAtLineStart = sregex.Length > 0 && sregex[0] == '^';
        rule.Name = rule.Name + ": " + sregex;
        var body = rule.MatchOnlyAtLineStart ? sregex[1..] : sregex;
        var expandedBody = ExpandAttributes(lexer, body);
        var isDynamic = s_stateReference.IsMatch(expandedBody);
        MonarchFastMatcher? fastMatcher = null;
        if (!isDynamic)
        {
            var (mask, canMatchEmpty) = MonarchFastMatch.ComputeFirstAsciiMask(expandedBody, lexer.IgnoreCase);
            rule.FirstAsciiMask = mask;
            rule.CanMatchEmpty = canMatchEmpty;
            fastMatcher = MonarchFastMatch.TryCreateFastMatcher(expandedBody, lexer.IgnoreCase, lexer.Unicode);
            rule.FastMatcher = fastMatcher;
        }
        else
        {
            rule.FirstAsciiMask = AsciiCharMask.All;
            rule.CanMatchEmpty = true;
        }

        // Skip expensive Regex IL compilation when a span fast-path matcher already handles the rule.
        var (regex, dynamic) = CompileRegExp(lexer, "^(?:" + body + ")", true, compile: fastMatcher is null);
        rule.SetSearchRegexFactory(() => CompileRegExp(lexer, body, true, compile: false));
        if (regex is not null)
        {
            rule.SetRegex(regex);
        }
        else
        {
            rule.SetDynamicRegex(dynamic!);
        }
    }

    /// <summary>
    /// Compiles a language definition: all regular expressions, case matches etc. are compiled and all include rules are
    /// expanded. Also compiles the bracket definitions, supplies defaults, and does many sanity checks.
    /// </summary>
    public static CompiledLexer Compile(string languageId, MonarchLanguage json, Action<string>? log = null)
    {
        ArgumentNullException.ThrowIfNull(json);

        // Create our lexer
        var lexer = new CompiledLexer
        {
            LanguageId = languageId,
            IncludeLF = json.IncludeLF ?? false,
            NoThrow = false, // raise exceptions during compilation
            MaxStack = 100,
            Start = json.Start,
            IgnoreCase = json.IgnoreCase ?? false,
            Unicode = json.Unicode ?? false,
            TokenPostfix = json.TokenPostfix ?? "." + languageId,
            DefaultToken = json.DefaultToken ?? "source",
            UsesEmbedded = false, // becomes true if we find a nextEmbedded action
            StateNames = new HashSet<string>(json.Tokenizer.Select(static s => s.Key), StringComparer.Ordinal),
            Attributes = json.Attributes,
            Log = log,
        };

        // Compile an array of rules into newrules where RegExp objects are created.
        void AddRules(string state, List<CompiledRule> newrules, IReadOnlyList<MonarchLanguageRule> rules)
        {
            foreach (var rule in rules)
            {
                if (rule.Include is { } includeText)
                {
                    var include = includeText;
                    if (include.Length > 0 && include[0] == '@')
                    {
                        include = include[1..]; // peel off starting @
                    }

                    if (!json.Tokenizer.TryGetValue(include, out var included))
                    {
                        throw MonarchCommon.CreateError(lexer, "include target '" + include + "' is not defined at: " + state);
                    }

                    AddRules(state + "." + include, newrules, included);
                }
                else
                {
                    var newrule = new CompiledRule(state);

                    // Set up new rule attributes
                    if (!rule.IsExpanded)
                    {
                        SetRegex(lexer, newrule, rule.Regex!);
                        if (rule.IsShortWithNext)
                        {
                            if (rule.Action!.IsString)
                            {
                                newrule.Action = CompileAction(lexer, newrule.Name, new MonarchAction { Token = rule.Action.Text, Next = rule.Next });
                            }
                            else if (rule.Action.Array is null)
                            {
                                newrule.Action = CompileAction(lexer, newrule.Name, rule.Action.WithNext(rule.Next));
                            }
                            else
                            {
                                // an array is an object in JavaScript too: upstream sets `next` as a property of the array,
                                // and compileAction, which compiles the array as a group, never reads it
                                newrule.Action = CompileAction(lexer, newrule.Name, rule.Action);
                            }
                        }
                        else
                        {
                            newrule.Action = CompileAction(lexer, newrule.Name, rule.Action);
                        }
                    }
                    else
                    {
                        if (string.IsNullOrEmpty(rule.Regex))
                        {
                            throw MonarchCommon.CreateError(lexer, "a rule must either be an array, or an object with a 'regex' or 'include' field at: " + state);
                        }

                        if (rule.Name is { } name)
                        {
                            newrule.Name = name;
                        }

                        SetRegex(lexer, newrule, rule.Regex);
                        newrule.Action = CompileAction(lexer, newrule.Name, rule.Action);
                    }

                    newrules.Add(newrule);
                }
            }
        }

        // compile the tokenizer rules
        if (json.Tokenizer.Count == 0)
        {
            throw MonarchCommon.CreateError(lexer, "a language definition must define the 'tokenizer' attribute as an object");
        }

        foreach (var (key, rules) in json.Tokenizer)
        {
            lexer.Start ??= key;
            var newrules = new List<CompiledRule>();
            AddRules("tokenizer." + key, newrules, rules);
            lexer.Tokenizer[key] = newrules;
            lexer.StateDispatch[key] = new CompiledStateDispatch(newrules);
        }

        // Set simple brackets
        IReadOnlyList<MonarchLanguageBracket> jsonBrackets = json.Brackets ??
        [
            new("{", "}", "delimiter.curly"),
            new("[", "]", "delimiter.square"),
            new("(", ")", "delimiter.parenthesis"),
            new("<", ">", "delimiter.angle"),
        ];

        var brackets = new List<CompiledBracket>();
        foreach (var desc in jsonBrackets)
        {
            if (desc.Open == desc.Close)
            {
                throw MonarchCommon.CreateError(lexer, "open and close brackets in a 'brackets' attribute must be different: " + desc.Open +
                    "\n hint: use the 'bracket' attribute if matching on equal brackets is required.");
            }

            brackets.Add(new CompiledBracket(
                desc.Token + lexer.TokenPostfix,
                MonarchCommon.FixCase(lexer, desc.Open),
                MonarchCommon.FixCase(lexer, desc.Close)));
        }

        lexer.Brackets = brackets;

        // Disable throw so the syntax highlighter goes, no matter what
        lexer.NoThrow = true;
        return lexer;
    }
}
