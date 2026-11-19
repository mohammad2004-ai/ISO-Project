// ==============================================================================
// ZU-ISO-System — Task 02-A: Centralized Position-Tracking PostgreSQL Lexical Scanner
// Target Framework: .NET 8.0 / .NET 9.0 / .NET 10.0
// Review Classification: REMEDIATED SOURCE (Task 02-A.24.1.22 — Source Delivery Integrity Repair)
// ==============================================================================

using System;
using System.Collections.Generic;

namespace ZU.IsoSystem.Api.Infrastructure.Migrations
{
    /// <summary>
    /// Stateful lexical scanner for PostgreSQL SQL payloads.
    /// Distinguishes seven disjoint lexical contexts: Code, SingleLineComment, BlockComment (nested),
    /// SingleQuotedString, EscapeString, DoubleQuotedIdentifier, and DollarQuotedString.
    /// Accurately detects prohibited psql meta-commands strictly within active SQL code.
    /// Rejects invalid embedded backslashes inside active SQL identifiers as syntax errors (error 42601).
    /// Supports PostgreSQL-compliant dollar-quoted string delimiters with full Unicode awareness
    /// (BMP, supplementary surrogate pairs, and combining marks).
    /// Source coordinates track 1-based lines and 1-based columns counting Unicode code points.
    /// </summary>
    public static class SqlPayloadLexicalScanner
    {
        private static readonly HashSet<string> PsqlDirectives = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "!", "g", "gexec", "gset", "gdesc", "crosstabview", "watch",
            "copy", "include", "i", "ir", "connect", "c", "set", "unset",
            "setenv", "echo", "q", "quit", "timing", "prompt", "cd"
        };

        public enum LexicalState
        {
            Code,
            SingleLineComment,
            BlockComment,
            SingleQuotedString,
            EscapeString,
            DoubleQuotedIdentifier,
            DollarQuotedString
        }

        /// <summary>
        /// Centralized character-consumption scanner context.
        /// Ensures every character consumed updates source line and column coordinates deterministically.
        /// Unifies newline accounting for LF (\n), CRLF (\r\n), and legacy CR (\r).
        /// Column convention counts Unicode code points (scalar values):
        /// - A BMP character advances Column by 1.
        /// - A supplementary character (UTF-16 surrogate pair) advances Column by exactly 1.
        /// - An unpaired surrogate is handled deterministically and advances Column by 1.
        /// - Newlines (CRLF, LF, CR) advance Line by 1 and reset Column to 1.
        /// </summary>
        private ref struct ScannerContext
        {
            private readonly string _sql;
            private readonly int _length;
            private int _index;

            public int Line { get; private set; }
            public int Column { get; private set; }
            public bool IsEof => _index >= _length;
            public int CurrentIndex => _index;
            public int Length => _length;

            public ScannerContext(string sql)
            {
                _sql = sql ?? string.Empty;
                _length = _sql.Length;
                _index = 0;
                Line = 1;
                Column = 1;
            }

            public char Peek(int offset = 0)
            {
                int pos = _index + offset;
                return pos < _length ? _sql[pos] : '\0';
            }

            public char Consume()
            {
                if (_index >= _length)
                    return '\0';

                char ch = _sql[_index++];
                if (ch == '\r')
                {
                    // Handle CRLF (\r\n) as a single logical newline sequence
                    if (_index < _length && _sql[_index] == '\n')
                    {
                        _index++;
                    }
                    Line++;
                    Column = 1;
                    return ch;
                }
                else if (ch == '\n')
                {
                    // Standalone LF (\n)
                    Line++;
                    Column = 1;
                    return ch;
                }
                else if (char.IsHighSurrogate(ch))
                {
                    if (_index < _length && char.IsLowSurrogate(_sql[_index]))
                    {
                        // Valid UTF-16 surrogate pair representing a single supplementary Unicode code point (U+10000..U+10FFFF)
                        _index++;
                        Column++;
                        return ch;
                    }

                    // Unpaired high surrogate: advance 1 column deterministically
                    Column++;
                    return ch;
                }
                else
                {
                    // BMP code point or unpaired low surrogate: advances Column by 1
                    Column++;
                    return ch;
                }
            }

            public void ConsumeCount(int count)
            {
                for (int k = 0; k < count && _index < _length; k++)
                {
                    Consume();
                }
            }

            public void ConsumeTo(int targetIndex)
            {
                while (_index < targetIndex && _index < _length)
                {
                    Consume();
                }
            }

            public void ConsumeString(string token)
            {
                if (string.IsNullOrEmpty(token))
                    return;

                int targetIndex = _index + token.Length;
                while (_index < targetIndex && _index < _length)
                {
                    Consume();
                }
            }

            public bool StartsWith(string token)
            {
                if (string.IsNullOrEmpty(token) || _index + token.Length > _length)
                    return false;

                return string.CompareOrdinal(_sql, _index, token, 0, token.Length) == 0;
            }

            /// <summary>
            /// Implements the PostgreSQL identifier character boundary check.
            /// In PostgreSQL (src/backend/parser/scan.l):
            ///   ident_start [A-Za-z\200-\377_]
            ///   ident_cont  [A-Za-z\200-\377_0-9\$]
            /// In UTF-8, all non-ASCII code points (>= 128) have UTF-8 bytes in the \200-\377 range,
            /// matching [A-Za-z\200-\377_0-9\$]. This includes BMP and supplementary characters.
            /// Returns true if the code point immediately preceding _index is part of an identifier token.
            /// Note: Backslash '\' is NOT an identifier character in PostgreSQL.
            /// </summary>
            public bool IsPrecededByIdentifierChar()
            {
                if (_index <= 0)
                    return false;

                // Check for supplementary Unicode code point (surrogate pair)
                if (_index >= 2 && char.IsSurrogatePair(_sql[_index - 2], _sql[_index - 1]))
                {
                    // Supplementary code points (U+10000..U+10FFFF) are >= 128, matching \200-\377 in scan.l
                    return true;
                }

                char p = _sql[_index - 1];
                return (p >= 'a' && p <= 'z') ||
                       (p >= 'A' && p <= 'Z') ||
                       (p >= '0' && p <= '9') ||
                       p == '_' ||
                       p == '$' ||
                       p >= 128;
            }

            /// <summary>
            /// Permitted horizontal whitespace for psql command boundary validation.
            /// Strictly restricted to ASCII space (0x20) and horizontal tab (0x09).
            /// Unrestricted char.IsWhiteSpace() is deliberately avoided to prevent non-ASCII Unicode
            /// whitespace (e.g. U+00A0, U+2003) or legacy control chars from creating invalid boundaries.
            /// </summary>
            private static bool IsPermittedHorizontalWhitespace(char c)
            {
                return c == ' ' || c == '\t';
            }

            /// <summary>
            /// Permitted line break terminators: LF (0x0A) and CR (0x0D).
            /// </summary>
            private static bool IsPermittedLineBreak(char c)
            {
                return c == '\n' || c == '\r';
            }

            /// <summary>
            /// Context-aware psql command-position validation (Task 02-A.24.1.20).
            /// In psql, a backslash meta-command is recognized ONLY when it occurs:
            /// 1. At the beginning of the payload (_index == 0), optionally preceded by permitted leading whitespace.
            /// 2. At the beginning of a physical line, after optional horizontal indentation (spaces or tabs).
            /// 3. After a completed SQL statement delimiter (';'), optionally followed by permitted whitespace.
            /// 
            /// Whitespace alone, when it follows an ordinary SQL token (identifier, number, expression)
            /// within an unfinished statement (e.g. "SELECT col \copy tbl"), is NOT sufficient and must
            /// NOT be classified as a psql directive (must throw SqlLexicalException for PostgreSQL syntax error 42601).
            /// </summary>
            public bool IsAtCommandBoundary()
            {
                if (_index <= 0)
                    return true;

                // Check for supplementary Unicode code point (surrogate pair) immediately before:
                // Surrogate pairs can never be whitespace, semicolons, or line breaks.
                if (_index >= 2 && char.IsSurrogatePair(_sql[_index - 2], _sql[_index - 1]))
                    return false;

                int i = _index - 1;

                // Skip permitted horizontal whitespace (spaces and tabs) immediately preceding the backslash
                while (i >= 0 && IsPermittedHorizontalWhitespace(_sql[i]))
                {
                    i--;
                }

                // Condition 1: At the beginning of the payload (only horizontal whitespace preceded backslash)
                if (i < 0)
                    return true;

                // Condition 2: At the beginning of a physical line (preceded by a line break, with optional horizontal indentation)
                if (IsPermittedLineBreak(_sql[i]))
                    return true;

                // Condition 3: After a completed SQL statement delimiter (';') with optional horizontal whitespace
                if (_sql[i] == ';')
                    return true;

                // Check for closed block comments preceding the backslash on the same line or payload start:
                // E.g., "/* header comment */ \set bar baz" (LEX_13) or "/* outer /* inner */ */ \set foo" (LEX_POS_03)
                if (i >= 1 && _sql[i] == '/' && _sql[i - 1] == '*')
                {
                    int commentScan = i;
                    int depth = 0;
                    bool inComment = false;

                    while (commentScan >= 1)
                    {
                        if (_sql[commentScan] == '/' && _sql[commentScan - 1] == '*')
                        {
                            depth++;
                            commentScan -= 2;
                            inComment = true;
                            continue;
                        }

                        if (inComment && _sql[commentScan] == '*' && _sql[commentScan - 1] == '/')
                        {
                            depth--;
                            commentScan -= 2;
                            if (depth == 0)
                            {
                                inComment = false;
                                while (commentScan >= 0 && IsPermittedHorizontalWhitespace(_sql[commentScan]))
                                {
                                    commentScan--;
                                }

                                if (commentScan >= 1 && _sql[commentScan] == '/' && _sql[commentScan - 1] == '*')
                                {
                                    continue;
                                }
                                break;
                            }
                            continue;
                        }

                        if (inComment)
                        {
                            commentScan--;
                            continue;
                        }

                        break;
                    }

                    if (depth == 0)
                    {
                        if (commentScan < 0)
                            return true; // Comments originated at beginning of payload
                        if (IsPermittedLineBreak(_sql[commentScan]))
                            return true; // Comments originated at beginning of physical line
                        if (_sql[commentScan] == ';')
                            return true; // Comments originated after statement delimiter ';'
                    }
                }

                // Whitespace alone following an ordinary SQL token within an unfinished statement is NOT a command boundary
                return false;
            }

            public string ExtractWord(int startIndex, int endIndex)
            {
                int len = endIndex - startIndex;
                return len > 0 ? _sql.Substring(startIndex, len) : string.Empty;
            }
        }

        /// <summary>
        /// Determines whether the character at the specified index represents a valid
        /// PostgreSQL unquoted identifier start character.
        /// In PostgreSQL (src/backend/parser/scan.l):
        ///   ident_start [A-Za-z\200-\377_]
        /// In UTF-8, all non-ASCII code points (>= 128, including BMP, supplementary code points,
        /// and combining marks) match \200-\377 in ident_start.
        /// ASCII digits [0-9], dollar '$', punctuation, and whitespace are NOT valid identifier starts.
        /// </summary>
        private static bool IsValidIdentifierStart(string sql, int index)
        {
            if (index >= sql.Length)
                return false;

            char c = sql[index];

            // ASCII identifier start: [A-Za-z_]
            if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_')
                return true;

            // ASCII characters < 128 (digits, $, punctuation, whitespace) cannot start an identifier
            if (c < 128)
                return false;

            // In PostgreSQL UTF-8, all non-ASCII code points (>= 128) match \200-\377
            return true;
        }

        /// <summary>
        /// Determines whether the character at the specified index represents a valid
        /// PostgreSQL unquoted identifier continuation character for dollar tags.
        /// In PostgreSQL (src/backend/parser/scan.l and doc §4.1.2.4):
        ///   Tag follows unquoted identifier rules, except that it CANNOT contain a dollar sign '$'.
        ///   ident_cont without '$': [A-Za-z\200-\377_0-9]
        /// </summary>
        private static bool IsValidTagContinuation(string sql, int index)
        {
            if (index >= sql.Length)
                return false;

            char c = sql[index];

            // ASCII continuation characters: [A-Za-z0-9_]
            if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_')
                return true;

            // Dollar sign '$' is strictly prohibited inside dollar tags per PostgreSQL §4.1.2.4
            if (c == '$')
                return false;

            // Other ASCII characters < 128 (punctuation, operators, whitespace) are invalid tag characters
            if (c < 128)
                return false;

            // In PostgreSQL UTF-8, all non-ASCII code points (>= 128) match \200-\377
            return true;
        }

        /// <summary>
        /// Scans the SQL payload character by character.
        /// Throws <see cref="PsqlDirectiveException"/> with exact line and column if a prohibited psql directive is detected.
        /// Throws <see cref="SqlLexicalException"/> if an invalid embedded backslash, unterminated construct, or ambiguous escape is found.
        /// </summary>
        /// <param name="sql">Raw SQL payload string to inspect.</param>
        public static void ScanAndValidate(string sql)
        {
            if (string.IsNullOrEmpty(sql))
                return;

            var ctx = new ScannerContext(sql);
            var state = LexicalState.Code;
            int blockCommentDepth = 0;
            string dollarTag = string.Empty;

            while (!ctx.IsEof)
            {
                char c = ctx.Peek();

                switch (state)
                {
                    case LexicalState.Code:
                        // 1. Single-line comment start: --
                        if (c == '-' && ctx.Peek(1) == '-')
                        {
                            ctx.ConsumeCount(2);
                            state = LexicalState.SingleLineComment;
                            continue;
                        }

                        // 2. Block comment start: /*
                        if (c == '/' && ctx.Peek(1) == '*')
                        {
                            ctx.ConsumeCount(2);
                            state = LexicalState.BlockComment;
                            blockCommentDepth = 1;
                            continue;
                        }

                        // 3. PostgreSQL escape string literal start: E'...' or e'...'
                        // Must be in a valid lexical position (preceded by token boundary / non-identifier)
                        if ((c == 'E' || c == 'e') && ctx.Peek(1) == '\'')
                        {
                            if (!ctx.IsPrecededByIdentifierChar())
                            {
                                ctx.ConsumeCount(2);
                                state = LexicalState.EscapeString;
                                continue;
                            }
                        }

                        // 4. Standard single-quoted string literal start: '...'
                        if (c == '\'')
                        {
                            ctx.Consume();
                            state = LexicalState.SingleQuotedString;
                            continue;
                        }

                        // 5. Double-quoted identifier start: "..."
                        if (c == '"')
                        {
                            ctx.Consume();
                            state = LexicalState.DoubleQuotedIdentifier;
                            continue;
                        }

                        // 6. Dollar-quoted string literal start: $$ or $tag$
                        // Preceding-character boundary: delimiter cannot be preceded by an identifier character
                        if (c == '$' && !ctx.IsPrecededByIdentifierChar())
                        {
                            int startIdx = ctx.CurrentIndex;
                            int tagEnd = startIdx + 1;

                            // Case A: Anonymous tag $$
                            if (tagEnd < ctx.Length && sql[tagEnd] == '$')
                            {
                                dollarTag = "$$";
                                ctx.ConsumeCount(2);
                                state = LexicalState.DollarQuotedString;
                                continue;
                            }

                            // Case B: Positional parameter token check (e.g. $1, $2, $10)
                            // A dollar sign followed by an ASCII digit is a query parameter token, not a tag.
                            if (tagEnd < ctx.Length && sql[tagEnd] >= '0' && sql[tagEnd] <= '9')
                            {
                                ctx.Consume();
                                continue;
                            }

                            // Case C: Named tag $tag$
                            // PostgreSQL §4.1.2.4: Tag follows unquoted identifier rules, cannot contain '$'
                            if (tagEnd < ctx.Length && IsValidIdentifierStart(sql, tagEnd))
                            {
                                tagEnd += char.IsSurrogatePair(sql, tagEnd) ? 2 : 1;
                                bool invalidTagChar = false;

                                while (tagEnd < ctx.Length && sql[tagEnd] != '$')
                                {
                                    if (!IsValidTagContinuation(sql, tagEnd))
                                    {
                                        invalidTagChar = true;
                                        break;
                                    }
                                    tagEnd += char.IsSurrogatePair(sql, tagEnd) ? 2 : 1;
                                }

                                if (!invalidTagChar && tagEnd < ctx.Length && sql[tagEnd] == '$')
                                {
                                    dollarTag = ctx.ExtractWord(startIdx, tagEnd + 1);
                                    ctx.ConsumeTo(tagEnd + 1);
                                    state = LexicalState.DollarQuotedString;
                                    continue;
                                }
                            }

                            // Standalone $ token or unclosed tag candidate
                            ctx.Consume();
                            continue;
                        }

                        // 7. Check for backslash in active SQL code:
                        // A backslash may be classified as a prohibited psql client directive (\copy, \gset, etc.)
                        // ONLY when it appears at an authorized context-aware command position (Task 02-A.24.1.20/22):
                        // 1. At the beginning of the payload (_index == 0), optionally preceded by permitted horizontal whitespace.
                        // 2. At the beginning of a physical line, after optional horizontal indentation (spaces or tabs).
                        // 3. After a completed SQL statement delimiter (';'), optionally followed by permitted horizontal whitespace.
                        // Whitespace alone following an ordinary SQL token within an unfinished statement is NOT a command boundary
                        // and triggers PostgreSQL syntax error 42601 (SqlLexicalException, never PsqlDirectiveException).
                        if (c == '\\')
                        {
                            int backslashLine = ctx.Line;
                            int backslashColumn = ctx.Column;

                            if (!ctx.IsAtCommandBoundary())
                            {
                                bool isEmbedded = ctx.IsPrecededByIdentifierChar();
                                string contextDesc = isEmbedded ? "embedded backslash '\\' in SQL identifier or token" : "backslash '\\' in active SQL code";
                                throw new SqlLexicalException(
                                    $"SYNTAX ERROR: Invalid {contextDesc} at line {backslashLine}, col {backslashColumn}. " +
                                    "Backslashes in active SQL code trigger PostgreSQL syntax error 42601 and are not valid psql command boundaries.",
                                    backslashLine,
                                    backslashColumn);
                            }

                            int cmdStart = ctx.CurrentIndex + 1;
                            int cmdEnd = cmdStart;

                            if (cmdStart < ctx.Length && sql[cmdStart] == '!')
                            {
                                // Non-alphabetic psql OS shell command: \!
                                cmdEnd = cmdStart + 1;
                            }
                            else
                            {
                                while (cmdEnd < ctx.Length && ((sql[cmdEnd] >= 'a' && sql[cmdEnd] <= 'z') ||
                                                               (sql[cmdEnd] >= 'A' && sql[cmdEnd] <= 'Z')))
                                {
                                    cmdEnd++;
                                }
                            }

                            string commandName = ctx.ExtractWord(cmdStart, cmdEnd);
                            if (PsqlDirectives.Contains(commandName))
                            {
                                throw new PsqlDirectiveException(commandName, backslashLine, backslashColumn);
                            }

                            // Stray backslash at command boundary in active code triggers syntax error 42601
                            throw new SqlLexicalException(
                                $"SYNTAX ERROR: Prohibited backslash '\\{(string.IsNullOrEmpty(commandName) ? string.Empty : commandName)}' at line {backslashLine}, col {backslashColumn}. " +
                                "Stray backslashes in active SQL code trigger PostgreSQL syntax error 42601.",
                                backslashLine,
                                backslashColumn);
                        }

                        ctx.Consume();
                        break;

                    case LexicalState.SingleLineComment:
                        char consumed = ctx.Consume();
                        if (consumed == '\n' || consumed == '\r')
                        {
                            state = LexicalState.Code;
                        }
                        break;

                    case LexicalState.BlockComment:
                        // Nested block comment opening: /*
                        if (c == '/' && ctx.Peek(1) == '*')
                        {
                            ctx.ConsumeCount(2);
                            blockCommentDepth++;
                            continue;
                        }

                        // Block comment closing: */
                        if (c == '*' && ctx.Peek(1) == '/')
                        {
                            ctx.ConsumeCount(2);
                            blockCommentDepth--;
                            if (blockCommentDepth == 0)
                            {
                                state = LexicalState.Code;
                            }
                            continue;
                        }

                        ctx.Consume();
                        break;

                    case LexicalState.SingleQuotedString:
                        if (c == '\'')
                        {
                            // Doubled single quote escape: ''
                            if (ctx.Peek(1) == '\'')
                            {
                                ctx.ConsumeCount(2);
                                continue;
                            }

                            ctx.Consume();
                            state = LexicalState.Code;
                            continue;
                        }

                        // Conservative rejection of ambiguous \' in standard strings
                        if (c == '\\' && ctx.Peek(1) == '\'')
                        {
                            throw new SqlLexicalException(
                                $"AMBIGUOUS ESCAPE ERROR: Backslash-escaped quote (\\') encountered at line {ctx.Line}, col {ctx.Column} in standard single-quoted string. " +
                                "Under standard_conforming_strings = on, backslashes do not escape quotes. Use E'...' or doubled quotes ('').",
                                ctx.Line,
                                ctx.Column);
                        }

                        ctx.Consume();
                        break;

                    case LexicalState.EscapeString:
                        if (c == '\\')
                        {
                            // In PostgreSQL E'...', backslash escapes next character (e.g. \', \\, \n)
                            ctx.Consume();
                            if (!ctx.IsEof)
                            {
                                ctx.Consume();
                            }
                            continue;
                        }

                        if (c == '\'')
                        {
                            // Doubled single quote escape in E'...'
                            if (ctx.Peek(1) == '\'')
                            {
                                ctx.ConsumeCount(2);
                                continue;
                            }

                            ctx.Consume();
                            state = LexicalState.Code;
                            continue;
                        }

                        ctx.Consume();
                        break;

                    case LexicalState.DoubleQuotedIdentifier:
                        if (c == '"')
                        {
                            // Doubled double quote escape in "..."
                            if (ctx.Peek(1) == '"')
                            {
                                ctx.ConsumeCount(2);
                                continue;
                            }

                            ctx.Consume();
                            state = LexicalState.Code;
                            continue;
                        }

                        ctx.Consume();
                        break;

                    case LexicalState.DollarQuotedString:
                        // Exact tag matching for dollar quote termination
                        if (ctx.StartsWith(dollarTag))
                        {
                            ctx.ConsumeString(dollarTag);
                            state = LexicalState.Code;
                            continue;
                        }

                        ctx.Consume();
                        break;
                }
            }

            // Post-scan lexical integrity validation
            if (state == LexicalState.BlockComment)
            {
                throw new SqlLexicalException(
                    $"SYNTAX ERROR: Unterminated block comment /* ... */ at end of SQL payload (nesting depth: {blockCommentDepth}).",
                    ctx.Line,
                    ctx.Column);
            }

            if (state == LexicalState.SingleQuotedString)
            {
                throw new SqlLexicalException(
                    "SYNTAX ERROR: Unterminated single-quoted string literal at end of SQL payload.",
                    ctx.Line,
                    ctx.Column);
            }

            if (state == LexicalState.EscapeString)
            {
                throw new SqlLexicalException(
                    "SYNTAX ERROR: Unterminated escape string literal (E'...') at end of SQL payload.",
                    ctx.Line,
                    ctx.Column);
            }

            if (state == LexicalState.DoubleQuotedIdentifier)
            {
                throw new SqlLexicalException(
                    "SYNTAX ERROR: Unterminated double-quoted identifier at end of SQL payload.",
                    ctx.Line,
                    ctx.Column);
            }

            if (state == LexicalState.DollarQuotedString)
            {
                throw new SqlLexicalException(
                    $"SYNTAX ERROR: Unterminated dollar-quoted string literal at end of SQL payload (expected tag: '{dollarTag}').",
                    ctx.Line,
                    ctx.Column);
            }
        }
    }

    /// <summary>
    /// Base exception thrown when a SQL payload violates lexical, syntactic, or security constraints.
    /// Inherits from <see cref="InvalidOperationException"/> to maintain backward compatibility with general callers.
    /// Exposes source Line and Column coordinates when available.
    /// </summary>
    public class SqlLexicalException : InvalidOperationException
    {
        public int Line { get; }
        public int Column { get; }

        public SqlLexicalException(string message) : base(message)
        {
            Line = 0;
            Column = 0;
        }

        public SqlLexicalException(string message, int line, int column) : base(message)
        {
            Line = line;
            Column = column;
        }

        public SqlLexicalException(string message, Exception innerException) : base(message, innerException)
        {
            Line = 0;
            Column = 0;
        }

        public SqlLexicalException(string message, int line, int column, Exception innerException) : base(message, innerException)
        {
            Line = line;
            Column = column;
        }
    }

    /// <summary>
    /// Structured exception thrown when a prohibited psql client directive is detected within an active SQL code block.
    /// Inherits from <see cref="SqlLexicalException"/> and exposes structured Line, Column, and DirectiveName properties.
    /// </summary>
    public sealed class PsqlDirectiveException : SqlLexicalException
    {
        public string DirectiveName { get; }

        public PsqlDirectiveException(string directiveName, int line, int column)
            : base($"CRITICAL ERROR: Migration payload contains prohibited psql client meta-command '\\{directiveName}' at line {line}, col {column}. Npgsql requires pure ANSI/PostgreSQL SQL commands; psql directives trigger syntax error 42601.", line, column)
        {
            DirectiveName = directiveName ?? string.Empty;
        }

        public PsqlDirectiveException(string message) : base(message, 0, 0)
        {
            DirectiveName = string.Empty;
        }
    }
}
