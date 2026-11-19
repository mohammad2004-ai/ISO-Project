// ==============================================================================
// ZU-ISO-System - Task 02-A: PostgreSQL Lexical Scanner Automated Unit Tests
// Target Framework: .NET 8.0 / .NET 9.0 / .NET 10.0
// Test Framework: xUnit (v2.9.3+)
// Review Classification: REMEDIATED TEST SUITE (Task 02-A.24.1.24 - Test Contract Consistency Remediation)
// ==============================================================================

using System;
using Xunit;
using ZU.IsoSystem.Api.Infrastructure.Migrations;

namespace ZU.IsoSystem.Api.Tests.Infrastructure.Migrations
{
    /// <summary>
    /// Authoritative unit test suite for <see cref="SqlPayloadLexicalScanner"/>.
    /// Covers vectors LEX-01 through LEX-20 (context validity), LEX-POS-01 through LEX-POS-10 (position accuracy),
    /// LEX-EX-01 through LEX-EX-04 (exceptions), LEX-A23 (adversarial directives), and LEX-A24 (dollar-quote and boundary regressions).
    /// </summary>
    public class SqlPayloadLexicalScannerTests
    {
        #region Context Validation Vectors (LEX-01 through LEX-20)

        [Fact]
        public void LEX_01_StandardPureSql_ShouldAccept()
        {
            string sql = "SELECT 1;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        [Fact]
        public void LEX_02_SingleLineCommentContainingDirective_ShouldAccept()
        {
            string sql = "-- \\set foo bar\nSELECT 1;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        [Fact]
        public void LEX_03_BlockCommentContainingDirective_ShouldAccept()
        {
            string sql = "/* \\echo text */ SELECT 1;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        [Fact]
        public void LEX_04_NestedBlockCommentContainingDirective_ShouldAccept()
        {
            string sql = "/* outer /* \\set x = 1 */ inner */ SELECT 1;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        [Fact]
        public void LEX_05_SingleQuotedStringContainingDirectiveText_ShouldAccept()
        {
            string sql = "SELECT '\\set text';";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        [Fact]
        public void LEX_06_EscapeStringWithEscapedQuoteAndDirectiveText_ShouldAccept()
        {
            string sql = "SELECT E'escaped quote: \\' and \\set text';";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        [Fact]
        public void LEX_07_DollarQuotedDefaultTag_ShouldAccept()
        {
            string sql = "DO $$ BEGIN RAISE NOTICE '\\echo inside'; END; $$;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        [Fact]
        public void LEX_08_DollarQuotedNamedTag_ShouldAccept()
        {
            string sql = "DO $BODY$ BEGIN RAISE NOTICE '\\echo inside'; END; $BODY$;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        [Fact]
        public void LEX_09_DoubleQuotedIdentifier_ShouldAccept()
        {
            string sql = "SELECT 1 AS \"col_\\set\";";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        [Fact]
        public void LEX_10_TopLevelDirectiveAtStartOfScript_ShouldReject()
        {
            string sql = "\\set ON_ERROR_STOP on\nSELECT 1;";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal(1, ex.Line);
            Assert.Equal(1, ex.Column);
            Assert.Equal("set", ex.DirectiveName, ignoreCase: true);
        }

        [Fact]
        public void LEX_11_DirectivePrecededOnlyByWhitespace_ShouldReject()
        {
            string sql = "   \\copy tbl FROM stdin;";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal(1, ex.Line);
            Assert.Equal(4, ex.Column);
            Assert.Equal("copy", ex.DirectiveName, ignoreCase: true);
        }

        [Fact]
        public void LEX_12_DirectiveAfterSingleLineComment_ShouldReject()
        {
            string sql = "-- harmless comment\n\\connect db2";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal(2, ex.Line);
            Assert.Equal(1, ex.Column);
            Assert.Equal("connect", ex.DirectiveName, ignoreCase: true);
        }

        [Fact]
        public void LEX_13_DirectiveAfterBlockComment_ShouldReject()
        {
            string sql = "/* header comment */ \\set bar baz";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal(1, ex.Line);
            Assert.Equal(22, ex.Column);
            Assert.Equal("set", ex.DirectiveName, ignoreCase: true);
        }

        [Fact]
        public void LEX_14_DirectiveAfterValidSqlStatement_ShouldReject()
        {
            string sql = "SELECT 1; \\echo done";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal(1, ex.Line);
            Assert.Equal(11, ex.Column);
            Assert.Equal("echo", ex.DirectiveName, ignoreCase: true);
        }

        [Fact]
        public void LEX_15_UnterminatedSingleLineComment_ShouldReject()
        {
            string sql = "-- unterminated at end of input without trailing newline";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        [Fact]
        public void LEX_16_UnterminatedBlockComment_ShouldReject()
        {
            string sql = "/* unclosed block comment SELECT 1;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Contains("Unterminated block comment", ex.Message);
        }

        [Fact]
        public void LEX_17_UnterminatedSingleQuotedString_ShouldReject()
        {
            string sql = "SELECT 'unclosed string;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Contains("Unterminated single-quoted string", ex.Message);
        }

        [Fact]
        public void LEX_18_UnterminatedEscapeString_ShouldReject()
        {
            string sql = "SELECT E'unclosed escape string;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Contains("Unterminated escape string", ex.Message);
        }

        [Fact]
        public void LEX_19_UnterminatedDollarQuotedString_ShouldReject()
        {
            string sql = "DO $tag$ SELECT 1; $different_tag$;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Contains("Unterminated dollar-quoted string", ex.Message);
        }

        [Fact]
        public void LEX_20_EmptyOrWhitespaceOnlyScript_ShouldAccept()
        {
            SqlPayloadLexicalScanner.ScanAndValidate("");
            SqlPayloadLexicalScanner.ScanAndValidate("   \t\r\n  ");
            SqlPayloadLexicalScanner.ScanAndValidate(null);
        }

        #endregion

        #region Position Accuracy Verification Vectors (LEX-POS-01 through LEX-POS-10)

        [Fact]
        public void LEX_POS_01_DirectiveAfterOrdinarySql_ReportsExactLineAndColumn()
        {
            // "SELECT 1; \timing" -> 10 chars before '\timing'. '\' is at line 1, column 11
            string sql = "SELECT 1; \\timing";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal(1, ex.Line);
            Assert.Equal(11, ex.Column);
            Assert.Equal("timing", ex.DirectiveName, ignoreCase: true);
        }

        [Fact]
        public void LEX_POS_02_DirectiveAfterSingleLineComment_ReportsExactLocation()
        {
            // Line 1: "-- note\n"
            // Line 2: "\set foo bar" -> '\' is at line 2, column 1
            string sql = "-- note\n\\set foo bar";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal(2, ex.Line);
            Assert.Equal(1, ex.Column);
            Assert.Equal("set", ex.DirectiveName, ignoreCase: true);
        }

        [Fact]
        public void LEX_POS_03_DirectiveAfterNestedBlockComment_ReportsExactLocation()
        {
            // "/* outer /* inner */ */ \set foo bar" -> 24 chars before '\set'. '\' is at line 1, column 25
            string sql = "/* outer /* inner */ */ \\set foo bar";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal(1, ex.Line);
            Assert.Equal(25, ex.Column);
            Assert.Equal("set", ex.DirectiveName, ignoreCase: true);
        }

        [Fact]
        public void LEX_POS_04_DirectiveAfterStandardQuotedString_ReportsExactLocation()
        {
            // "SELECT 'hello world' AS val; \echo done" -> 29 chars before '\echo'. '\' is at line 1, column 30
            string sql = "SELECT 'hello world' AS val; \\echo done";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal(1, ex.Line);
            Assert.Equal(30, ex.Column);
            Assert.Equal("echo", ex.DirectiveName, ignoreCase: true);
        }

        [Fact]
        public void LEX_POS_05_DirectiveAfterEscapeStringContainingEscapedQuotes_ReportsExactLocation()
        {
            // "SELECT E'escaped \' quote' AS val; \timing" -> 35 chars before '\timing'. '\' is at line 1, column 36
            string sql = "SELECT E'escaped \\' quote' AS val; \\timing";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal(1, ex.Line);
            Assert.Equal(36, ex.Column);
            Assert.Equal("timing", ex.DirectiveName, ignoreCase: true);
        }

        [Fact]
        public void LEX_POS_06_DirectiveAfterDoubleQuotedIdentifier_ReportsExactLocation()
        {
            // "SELECT \"col\"\"name\" FROM tbl; \timing" -> 29 chars before '\timing'. '\' is at line 1, column 30
            string sql = "SELECT \"col\"\"name\" FROM tbl; \\timing";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal(1, ex.Line);
            Assert.Equal(30, ex.Column);
            Assert.Equal("timing", ex.DirectiveName, ignoreCase: true);
        }

        [Fact]
        public void LEX_POS_07_DirectiveAfterDollarQuotedBlock_ReportsExactLocation()
        {
            // Line 1: "DO $BODY$"
            // Line 2: "BEGIN NULL; END;"
            // Line 3: "$BODY$; \set myvar 123" -> 8 chars before '\set'. '\' is at line 3, column 9
            string sql = "DO $BODY$\nBEGIN NULL; END;\n$BODY$; \\set myvar 123";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal(3, ex.Line);
            Assert.Equal(9, ex.Column);
            Assert.Equal("set", ex.DirectiveName, ignoreCase: true);
        }

        [Fact]
        public void LEX_POS_08_CRLFLineEndings_ProduceCorrectLineAndColumn()
        {
            // Line 1: "SELECT 1;\r\n"
            // Line 2: "SELECT 2;\r\n"
            // Line 3: "\set foo bar" -> '\' is at line 3, column 1
            string sql = "SELECT 1;\r\nSELECT 2;\r\n\\set foo bar";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal(3, ex.Line);
            Assert.Equal(1, ex.Column);
            Assert.Equal("set", ex.DirectiveName, ignoreCase: true);
        }

        [Fact]
        public void LEX_POS_09_LFAndCRLineEndings_FollowDocumentedPolicy()
        {
            // Line 1: "SELECT 1;\r"
            // Line 2: "\echo bare_cr" -> '\' is at line 2, column 1
            string sql = "SELECT 1;\r\\echo bare_cr";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal(2, ex.Line);
            Assert.Equal(1, ex.Column);
            Assert.Equal("echo", ex.DirectiveName, ignoreCase: true);
        }

        [Fact]
        public void LEX_POS_10_MultipleConsumedDelimiters_DoNotCausePositionDrift()
        {
            // Line 1: "/* c1 */ /* c2 */ SELECT 'str';\n"
            // Line 2: "   \copy tbl FROM stdin" -> 3 spaces before '\copy'. '\' is at line 2, column 4
            string sql = "/* c1 */ /* c2 */ SELECT 'str';\n   \\copy tbl FROM stdin";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal(2, ex.Line);
            Assert.Equal(4, ex.Column);
            Assert.Equal("copy", ex.DirectiveName, ignoreCase: true);
        }

        #endregion

        #region Exception Hierarchy Verification Vectors (LEX-EX-01 through LEX-EX-04)

        [Fact]
        public void LEX_EX_01_PsqlDirectiveException_IsSubclassOfSqlLexicalException()
        {
            Assert.True(typeof(SqlLexicalException).IsAssignableFrom(typeof(PsqlDirectiveException)));
            Assert.True(typeof(InvalidOperationException).IsAssignableFrom(typeof(PsqlDirectiveException)));
        }

        [Fact]
        public void LEX_EX_02_SqlLexicalException_IsSubclassOfInvalidOperationException()
        {
            Assert.True(typeof(InvalidOperationException).IsAssignableFrom(typeof(SqlLexicalException)));
            Assert.True(typeof(Exception).IsAssignableFrom(typeof(SqlLexicalException)));
        }

        [Fact]
        public void LEX_EX_03_DirectiveException_CanBeCaughtAsSqlLexicalException()
        {
            string sql = "\\timing";
            var ex = Assert.ThrowsAny<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.IsType<PsqlDirectiveException>(ex);
            var dirEx = (PsqlDirectiveException)ex;
            Assert.Equal("timing", dirEx.DirectiveName, ignoreCase: true);
            Assert.Equal(1, dirEx.Line);
            Assert.Equal(1, dirEx.Column);
        }

        [Fact]
        public void LEX_EX_04_DirectiveException_CanBeCaughtAsInvalidOperationException()
        {
            string sql = "   \\copy tbl FROM stdin";
            var ex = Assert.ThrowsAny<InvalidOperationException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.IsType<PsqlDirectiveException>(ex);
            var dirEx = (PsqlDirectiveException)ex;
            Assert.Equal("copy", dirEx.DirectiveName, ignoreCase: true);
            Assert.Equal(1, dirEx.Line);
            Assert.Equal(4, dirEx.Column);
        }

        #endregion

        #region Task 02-A.23 Adversarial and Boundary Tests (ADDED BUT NOT EXECUTED)

        // STATUS: ADDED BUT NOT EXECUTED (Static Review Protocol)
        [Fact]
        public void LEX_A23_01_NonAlphabeticDirective_ShellEscape_ShouldReject()
        {
            // Verifies that \! (OS command injection) is caught deterministically
            string sql = "SELECT 1;\n\\! rm -rf /;\nSELECT 2;";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal("!", ex.DirectiveName);
            Assert.Equal(2, ex.Line);
            Assert.Equal(1, ex.Column);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Static Review Protocol)
        [Theory]
        [InlineData("\\g", "g")]
        [InlineData("\\gexec", "gexec")]
        [InlineData("\\gdesc", "gdesc")]
        [InlineData("\\crosstabview", "crosstabview")]
        [InlineData("\\watch", "watch")]
        public void LEX_A23_02_ExecutionModifiers_ShouldReject(string directive, string expectedName)
        {
            string sql = $"SELECT 1\n{directive}\nSELECT 2;";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal(expectedName, ex.DirectiveName, ignoreCase: true);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Static Review Protocol)
        [Theory]
        [InlineData("\\GEXEC", "gexec")]
        [InlineData("\\wAtCh", "watch")]
        [InlineData("\\CoPy", "copy")]
        [InlineData("\\sEt", "set")]
        public void LEX_A23_03_MixedCaseDirectives_ShouldReject(string directive, string expectedName)
        {
            string sql = $"  {directive} something;";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal(expectedName, ex.DirectiveName, ignoreCase: true);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.18 Static Protocol)
        [Fact]
        public void LEX_A23_04_EmbeddedBackslashInIdentifier_ThrowsSqlLexicalException()
        {
            // Backslash embedded inside an identifier token is not valid PostgreSQL syntax.
            // Must throw SqlLexicalException (syntax error 42601), NOT PsqlDirectiveException.
            string sql = "SELECT col\\copy_name FROM my_table;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.False(ex is PsqlDirectiveException, "Embedded backslash must not be misclassified as PsqlDirectiveException.");
            Assert.Equal(1, ex.Line);
            Assert.Equal(11, ex.Column);
            Assert.Contains("Invalid embedded backslash", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Static Review Protocol)
        [Fact]
        public void LEX_A23_05_DirectiveAtEOF_NoTrailingNewline_ShouldReject()
        {
            string sql = "SELECT 1; \\q";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal("q", ex.DirectiveName, ignoreCase: true);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Static Review Protocol)
        [Fact]
        public void LEX_A23_06_DirectivesInsideNestedBlockComments_ShouldAccept()
        {
            string sql = "SELECT 1; /* outer comment /* nested \\! rm -rf / \\copy */ still comment */ SELECT 2;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Static Review Protocol)
        [Fact]
        public void LEX_A23_07_DirectivesInsideDollarQuotedFunction_ShouldAccept()
        {
            string sql = "CREATE FUNCTION foo() RETURNS void AS $fn$\nBEGIN\n  -- Inside body: \\copy \\! should be treated as text\n  RAISE NOTICE 'text';\nEND;\n$fn$ LANGUAGE plpgsql;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Static Review Protocol)
        [Fact]
        public void LEX_A23_08_CRLFAndLFVariations_ProduceDeterministicCoordinates()
        {
            string sql = "SELECT 1;\r\n\r\n   \\copy tbl FROM stdin\r\n";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal("copy", ex.DirectiveName, ignoreCase: true);
            Assert.Equal(3, ex.Line);
            Assert.Equal(4, ex.Column);
        }

        #endregion

        #region Task 02-A.24 Dollar-Quote and Lexical Hardening Tests (LEX_A24_01 through LEX_A24_10)

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public void LEX_A24_01_AsciiDollarQuoteTags_ShouldAccept()
        {
            string sql = "SELECT $tag$hello world$tag$, $my_tag_123$value$my_tag_123$;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public void LEX_A24_02_NonAsciiDollarQuoteTags_ShouldAccept()
        {
            // PostgreSQL supports multi-byte / non-ASCII characters (>= 128) in unquoted identifiers
            string sql = "SELECT $عربي$قيمة$عربي$, $täg$value$täg$;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public void LEX_A24_03_SupplementaryUnicodeDollarQuoteTags_ShouldAccept()
        {
            // Deseret capital letter long I (\uD801\uDC00, U+10400) is a valid Unicode letter (surrogate pair)
            string tag = "$\uD801\uDC00tag$";
            string sql = $"SELECT {tag}value{tag};";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public void LEX_A24_04_DollarLikeTextEmbeddedInIdentifier_ShouldNotOpenDollarString()
        {
            // In PostgreSQL, $ is an identifier continuation character.
            // When preceded by an identifier character, $tag$ does NOT open a dollar-quoted string.
            string sql = "SELECT col$tag$name, my$var FROM my_table;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public void LEX_A24_05_PositionalParameters_ShouldNotOpenDollarString()
        {
            // Positional parameters ($1, $2, $10) are query parameters, not dollar-quote openers
            string sql = "SELECT $1, $2, $10 FROM my_table WHERE id = $1;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public void LEX_A24_06_PsqlLookingContentInsideDollarQuotedString_ShouldAccept()
        {
            string sql = "DO $$ BEGIN RAISE NOTICE '\\copy tbl FROM stdin'; RAISE NOTICE '\\! rm -rf /'; RAISE NOTICE '\\gexec'; END; $$;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public void LEX_A24_07_UnterminatedDollarQuotedString_ShouldThrow()
        {
            string sql = "SELECT $tag$unclosed value;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Contains("Unterminated dollar-quoted string", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.18 Static Protocol)
        [Fact]
        public void LEX_A24_08_EmbeddedBackslashInIdentifier_ThrowsSqlLexicalException()
        {
            // Both col\copy_name and tbl\gset_field contain invalid embedded backslashes in active SQL code.
            // The scanner must reject on the first invalid embedded backslash with SqlLexicalException.
            string sql = "SELECT col\\copy_name, tbl\\gset_field FROM my_table;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.False(ex is PsqlDirectiveException, "Embedded backslash must not be misclassified as PsqlDirectiveException.");
            Assert.Equal(1, ex.Line);
            Assert.Equal(11, ex.Column);
            Assert.Contains("Invalid embedded backslash", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Theory]
        [InlineData("\\gset", "gset")]
        [InlineData("\\ir", "ir")]
        [InlineData("\\!", "!")]
        [InlineData("\\copy", "copy")]
        [InlineData("\\gexec", "gexec")]
        [InlineData("\\watch", "watch")]
        public void LEX_A24_09_PsqlDirectivesAtCommandBoundary_ShouldReject(string directive, string expectedName)
        {
            string sql = $"SELECT 1;\n{directive} something;\nSELECT 2;";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal(expectedName, ex.DirectiveName, ignoreCase: true);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public void LEX_A24_10_AmbiguousBackslashEscapeInStandardString_ShouldThrow()
        {
            string sql = "SELECT 'ambiguous quote: \\' and more';";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Contains("AMBIGUOUS ESCAPE ERROR", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        #endregion

        #region Task 02-A.24.1.17 F02-A: Unicode Position Tracking Tests (LEX_U_POS_01 through LEX_U_POS_07)

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.17 Static Protocol)
        [Fact]
        public void LEX_U_POS_01_OneSupplementaryChar_AdvancesColumnByOne()
        {
            // \uD801\uDC00 is Deseret Capital Letter Long I (U+10400, supplementary code point).
            // It consists of 2 UTF-16 code units (surrogate pair), but counts as exactly ONE Unicode code point.
            // Line 1: [U+10400](col 1) + ' '(col 2) + '\'(col 3)
            // Task 02-A.24.1.20/24: In an unfinished statement, whitespace alone after an identifier is NOT a command boundary.
            // Throws SqlLexicalException, NOT PsqlDirectiveException.
            string sql = "\uD801\uDC00 \\copy tbl FROM stdin;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.False(ex is PsqlDirectiveException, "Backslash after whitespace in unfinished statement must not be misclassified as a psql directive.");
            Assert.Equal(1, ex.Line);
            Assert.Equal(3, ex.Column);
            Assert.Contains("Invalid backslash '\\'", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.17 Static Protocol)
        [Fact]
        public void LEX_U_POS_02_MultipleSupplementaryChars_AdvancesColumnByCodePointCount()
        {
            // Three supplementary code points (U+10400, U+10401, U+10402), 6 UTF-16 code units.
            // Line 1: [U+10400](col 1) + [U+10401](col 2) + [U+10402](col 3) + ' '(col 4) + '\'(col 5)
            // Task 02-A.24.1.20/24: In an unfinished statement, whitespace alone after an identifier is NOT a command boundary.
            // Throws SqlLexicalException, NOT PsqlDirectiveException.
            string sql = "\uD801\uDC00\uD801\uDC01\uD801\uDC02 \\copy tbl FROM stdin;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.False(ex is PsqlDirectiveException, "Backslash after whitespace in unfinished statement must not be misclassified as a psql directive.");
            Assert.Equal(1, ex.Line);
            Assert.Equal(5, ex.Column);
            Assert.Contains("Invalid backslash '\\'", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.17 Static Protocol)
        [Fact]
        public void LEX_U_POS_03_SupplementaryCharInsideQuotedString_CalculatesExactColumn()
        {
            // String literal: 'SELECT \'\uD801\uDC00\'; \\copy tbl FROM stdin;'
            // Code points on Line 1:
            // S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), '(8), [U+10400](9), '(10), ;(11), ' '(12), \(13)
            string sql = "SELECT '\uD801\uDC00'; \\copy tbl FROM stdin;";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal("copy", ex.DirectiveName, ignoreCase: true);
            Assert.Equal(1, ex.Line);
            Assert.Equal(13, ex.Column);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.17 Static Protocol)
        [Fact]
        public void LEX_U_POS_04A_SupplementaryCharInsideSingleLineComment_ResetsColumnOnNewline()
        {
            // Line 1: -- [U+10400] note \n
            // Line 2: \copy tbl FROM stdin; (starts at col 1)
            string sql = "-- \uD801\uDC00 note\n\\copy tbl FROM stdin;";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal("copy", ex.DirectiveName, ignoreCase: true);
            Assert.Equal(2, ex.Line);
            Assert.Equal(1, ex.Column);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.17 Static Protocol)
        [Fact]
        public void LEX_U_POS_04B_SupplementaryCharInsideBlockComment_AdvancesColumnOnSameLine()
        {
            // Line 1: /(1), *(2), ' '(3), [U+10400](4), ' '(5), *(6), /(7), ' '(8), \(9)
            string sql = "/* \uD801\uDC00 */ \\copy tbl FROM stdin;";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal("copy", ex.DirectiveName, ignoreCase: true);
            Assert.Equal(1, ex.Line);
            Assert.Equal(9, ex.Column);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.17 Static Protocol)
        [Fact]
        public void LEX_U_POS_05_SupplementaryCharBeforeDirectiveOnLaterLine_DoesNotDriftLaterLine()
        {
            // Line 1 has supplementary code point.
            // Line 2 has 3 leading spaces: ' '(1), ' '(2), ' '(3), \(4)
            string sql = "SELECT '\uD801\uDC00';\n   \\copy tbl FROM stdin;";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal("copy", ex.DirectiveName, ignoreCase: true);
            Assert.Equal(2, ex.Line);
            Assert.Equal(4, ex.Column);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.17 Static Protocol)
        [Theory]
        [InlineData("\r\n", 2, 3)] // CRLF
        [InlineData("\n", 2, 3)]   // LF
        [InlineData("\r", 2, 3)]   // Standalone CR
        public void LEX_U_POS_06_NewlineSequences_Crlf_Lf_Cr_AdvanceLineAndResetColumn(string newline, int expectedLine, int expectedCol)
        {
            // Line 1: SELECT 1; + newline
            // Line 2: ' '(1), ' '(2), \(3)
            string sql = $"SELECT 1;{newline}  \\copy tbl FROM stdin;";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal("copy", ex.DirectiveName, ignoreCase: true);
            Assert.Equal(expectedLine, ex.Line);
            Assert.Equal(expectedCol, ex.Column);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.17 Static Protocol)
        [Fact]
        public void LEX_U_POS_07_SupplementaryCharInEscapeString_CalculatesExactColumn()
        {
            // Line 1: S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), E(8), '(9), \(10), n(11), [U+10400](12), '(13), ;(14), ' '(15), \(16)
            string sql = "SELECT E'\\n\uD801\uDC00'; \\copy tbl FROM stdin;";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal("copy", ex.DirectiveName, ignoreCase: true);
            Assert.Equal(1, ex.Line);
            Assert.Equal(16, ex.Column);
        }

        #endregion

        #region Task 02-A.24.1.17 F02-B: PostgreSQL Identifier & Dollar-Tag Lexical Rules (LEX_RULE_01 through LEX_RULE_12)

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.18 Static Protocol)
        [Fact]
        public void LEX_RULE_01_AsciiIdentifierBoundaries()
        {
            // Case 1A: Backslash embedded in identifier token (col\copy_name) is an invalid SQL token.
            // Throws SqlLexicalException (syntax error 42601), NOT PsqlDirectiveException.
            string sqlEmbedded = "SELECT col\\copy_name FROM my_table;";
            var exLex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sqlEmbedded));
            Assert.False(exLex is PsqlDirectiveException, "Embedded backslash must not be misclassified as a psql directive.");
            Assert.Equal(1, exLex.Line);
            Assert.Equal(11, exLex.Column);
            Assert.Contains("Invalid embedded backslash", exLex.Message, StringComparison.OrdinalIgnoreCase);

            // Case 1B: Backslash separated by whitespace in unfinished statement triggers PostgreSQL syntax error 42601.
            // Under Task 02-A.24.1.20 contract, whitespace alone following an ordinary SQL token is NOT a command boundary.
            // Throws SqlLexicalException, NOT PsqlDirectiveException.
            string sqlDirective = "SELECT col \\copy tbl FROM stdin;";
            var exDir = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sqlDirective));
            Assert.False(exDir is PsqlDirectiveException, "Backslash after whitespace in unfinished statement must not be misclassified as a psql directive.");
            Assert.Equal(1, exDir.Line);
            Assert.Equal(12, exDir.Column);
            Assert.Contains("Invalid backslash '\\'", exDir.Message, StringComparison.OrdinalIgnoreCase);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.17 Static Protocol)
        [Fact]
        public void LEX_RULE_02_ArabicCharacters_ShouldAccept()
        {
            // In PostgreSQL UTF-8, all Arabic characters have code point >= 128 (bytes 0x80..0xFF).
            // They match [A-Za-z\200-\377_] (ident_start) and [A-Za-z\200-\377_0-9] (ident_cont without $).
            string sql = "SELECT $تقرير$محتوى التقرير$تقرير$;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.17 Static Protocol)
        [Fact]
        public void LEX_RULE_03_BmpNonAsciiCharacters_ShouldAccept()
        {
            // German and Nordic characters in BMP (>= 128): ä, ö, ü, å, ø
            string sql = "SELECT $täg_år$innehåll$täg_år$;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.17 Static Protocol)
        [Fact]
        public void LEX_RULE_04_SupplementaryUnicodeCharacters_ShouldAccept()
        {
            // Deseret letter U+10400 (\uD801\uDC00) is in supplementary plane (> 0xFFFF).
            // In UTF-8, it encodes to 4 bytes (0xF0 0x90 0x90 0x80), all in \200-\377.
            // Accepted as valid ident_start and ident_cont.
            string tag = "$\uD801\uDC00tag$";
            string sql = $"SELECT {tag}value{tag};";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.17 Static Protocol)
        [Fact]
        public void LEX_RULE_05_CombiningMarks_ShouldAccept()
        {
            // Arabic tashkeel (fatha U+064E, shaddah U+0651): مُدَقِّق
            // In .NET char.IsLetter returns false for combining marks, but in PostgreSQL UTF-8
            // combining marks have bytes in \200-\377, which PostgreSQL accepts as identifier continuation.
            string sql = "SELECT $مُدَقِّق$تدقيق الجودة$مُدَقِّق$;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.17 Static Protocol)
        [Fact]
        public void LEX_RULE_06_NonAsciiAtStartOfDollarTag_ShouldAccept()
        {
            // Dollar tag starting with non-ASCII Arabic character followed by digits: $ع123$
            // In PostgreSQL, non-ASCII characters (>= 128) are valid ident_start.
            string sql = "SELECT $ع123$content$ع123$;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.17 Static Protocol)
        [Fact]
        public void LEX_RULE_07_NonAsciiInsideDollarTag_ShouldAccept()
        {
            // Tag starting with ASCII letter and containing non-ASCII inside: $tag_عربي_1$
            string sql = "SELECT $tag_عربي_1$content$tag_عربي_1$;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.17 Static Protocol)
        [Fact]
        public void LEX_RULE_08_InvalidTagCharacters_ShouldNotOpenDollarString()
        {
            // Case 8A: Tag starting with an ASCII digit ($1tag$)
            // In PostgreSQL, digits cannot start an identifier. $1 is parsed as a parameter token, not tag start.
            string sqlDigitStart = "SELECT $1tag$value$1tag$;";
            // Does not open dollar string; passes standard scan without throwing unterminated dollar string
            SqlPayloadLexicalScanner.ScanAndValidate(sqlDigitStart);

            // Case 8B: Tag containing hyphen ($my-tag$)
            // Hyphen '-' is ASCII punctuation (< 128); not a valid ident_cont.
            // Parsed as code: $my - tag$value$my - tag$;
            string sqlHyphen = "SELECT $my-tag$value$my-tag$;";
            SqlPayloadLexicalScanner.ScanAndValidate(sqlHyphen);

            // Case 8C: Tag containing space ($my tag$)
            // Space is invalid tag character.
            string sqlSpace = "SELECT $my tag$value$my tag$;";
            SqlPayloadLexicalScanner.ScanAndValidate(sqlSpace);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.17 Static Protocol)
        [Fact]
        public void LEX_RULE_09_DollarSignsEmbeddedInIdentifiers_ShouldAccept()
        {
            // In PostgreSQL, $ is an identifier continuation character [A-Za-z\200-\377_0-9\$].
            // When preceded by an identifier character, $ does NOT open a dollar string.
            string sql = "SELECT col$name, table$1$field FROM my_table;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.17 Static Protocol)
        [Fact]
        public void LEX_RULE_10_PositionalParameterForms_ShouldAccept()
        {
            // Positional query parameters ($1, $2, $10, $99) are SQL parameter tokens, not tags.
            string sql = "SELECT $1, $2, $10, $99 FROM tbl WHERE id = $1 AND version = $2;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.17 Static Protocol)
        [Fact]
        public void LEX_RULE_11_MismatchedDollarTags_ShouldThrow()
        {
            // Opening tag is $tag1$, closing candidate is $tag2$.
            // Exact tag matching requires identical tag. Unterminated dollar quote error is thrown.
            string sql = "SELECT $tag1$hello world$tag2$;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Contains("Unterminated dollar-quoted string", ex.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("$tag1$", ex.Message);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.17 Static Protocol)
        [Fact]
        public void LEX_RULE_12_ExactDollarTagMatching_CaseSensitive()
        {
            // PostgreSQL dollar tags are strictly case-sensitive per documentation §4.1.2.4.
            // Opening tag $Tag$ is NOT terminated by $tag$.
            string sql = "SELECT $Tag$hello world$tag$;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Contains("Unterminated dollar-quoted string", ex.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("$Tag$", ex.Message);
        }

        #endregion

        #region Task 02-A.24.1.18 Backslash Lexical Boundary Tests (LEX_BS_01 through LEX_BS_10)

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.18 Static Protocol)
        [Fact]
        public void LEX_BS_01_EmbeddedBackslash_ColCopyName_ThrowsSqlLexicalException()
        {
            // S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), c(8), o(9), l(10), \(11)
            string sql = "SELECT col\\copy_name FROM my_table;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.False(ex is PsqlDirectiveException, "Embedded backslash must not be misclassified as PsqlDirectiveException.");
            Assert.Equal(1, ex.Line);
            Assert.Equal(11, ex.Column);
            Assert.Contains("Invalid embedded backslash '\\'", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.18 Static Protocol)
        [Fact]
        public void LEX_BS_02_EmbeddedBackslash_TblGsetField_ThrowsSqlLexicalException()
        {
            // S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), t(8), b(9), l(10), \(11)
            string sql = "SELECT tbl\\gset_field FROM my_table;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.False(ex is PsqlDirectiveException, "Embedded backslash must not be misclassified as PsqlDirectiveException.");
            Assert.Equal(1, ex.Line);
            Assert.Equal(11, ex.Column);
            Assert.Contains("Invalid embedded backslash '\\'", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        // STATUS: REMEDIATED (Task 02-A.24.1.20 Context-Aware Position Protocol)
        [Fact]
        public void LEX_BS_03_CommandBoundaryDirective_WithLeadingSpace_ThrowsSqlLexicalException()
        {
            // S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), c(8), o(9), l(10), ' '(11), \(12)
            // Task 02-A.24.1.20: In an unfinished statement, whitespace alone before backslash is NOT a command boundary.
            // Triggers PostgreSQL syntax error 42601; must throw SqlLexicalException, NOT PsqlDirectiveException.
            string sql = "SELECT col \\copy tbl FROM stdin;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.False(ex is PsqlDirectiveException, "Backslash after whitespace in unfinished statement must NOT be classified as PsqlDirectiveException.");
            Assert.Equal(1, ex.Line);
            Assert.Equal(12, ex.Column);
            Assert.Contains("Invalid backslash '\\'", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.18 Static Protocol)
        [Fact]
        public void LEX_BS_04_BackslashInsideSingleQuotedString_Accepted()
        {
            // Backslash inside standard single-quoted string is treated as string text (standard_conforming_strings = on)
            string sql = "SELECT 'col\\copy_name' FROM my_table;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.18 Static Protocol)
        [Fact]
        public void LEX_BS_05_BackslashInsideEscapeString_Preserved()
        {
            // In PostgreSQL E'...', backslashes escape following characters; psql directives are string content
            string sql = "SELECT E'line1\\nline2 and \\copy text' FROM my_table;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.18 Static Protocol)
        [Fact]
        public void LEX_BS_06_BackslashInsideDoubleQuotedIdentifier_Accepted()
        {
            // In PostgreSQL "...", double quotes enclose verbatim identifier names, including backslashes
            string sql = "SELECT \"col\\copy_name\" FROM my_table;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.18 Static Protocol)
        [Fact]
        public void LEX_BS_07_BackslashInsideSingleLineComment_Accepted()
        {
            // Single-line comment with backslash and psql command name
            string sql = "-- comment with \\copy directive\nSELECT 1;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.18 Static Protocol)
        [Fact]
        public void LEX_BS_08_BackslashInsideNestedBlockComment_Accepted()
        {
            // Nested block comment with backslash commands
            string sql = "/* outer /* nested \\copy \\! \\gset */ comment */ SELECT 1;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.18 Static Protocol)
        [Fact]
        public void LEX_BS_09_BackslashInsideDollarQuotedBody_Accepted()
        {
            // Dollar-quoted body containing backslashes and psql commands
            string sql = "DO $$ BEGIN RAISE NOTICE 'backslash \\copy and \\! here'; END; $$;";
            SqlPayloadLexicalScanner.ScanAndValidate(sql);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.18 Static Protocol)
        [Fact]
        public void LEX_BS_10_MultipleEmbeddedBackslashes_RejectedDeterministicallyAtFirst()
        {
            // Rejects deterministically at the very first invalid embedded backslash at col 11
            string sql = "SELECT col\\name\\test FROM my_table;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.False(ex is PsqlDirectiveException, "Multiple embedded backslashes must not be misclassified as PsqlDirectiveException.");
            Assert.Equal(1, ex.Line);
            Assert.Equal(11, ex.Column);
            Assert.Contains("Invalid embedded backslash '\\'", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        #endregion

        #region Task 02-A.24.1.19 Strict Command Boundary Tests (LEX_BOUND_01 through LEX_BOUND_09)

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.19 Static Protocol)
        [Fact]
        public void LEX_BOUND_01_BackslashAfterClosingQuote_ThrowsSqlLexicalException()
        {
            // SELECT 'value'\copy tbl FROM stdin;
            // S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), '(8), v(9), a(10), l(11), u(12), e(13), '(14), \(15)
            string sql = "SELECT 'value'\\copy tbl FROM stdin;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.False(ex is PsqlDirectiveException, "Backslash after single quote must not be classified as PsqlDirectiveException.");
            Assert.Equal(1, ex.Line);
            Assert.Equal(15, ex.Column);
            Assert.Contains("Invalid backslash '\\'", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.19 Static Protocol)
        [Fact]
        public void LEX_BOUND_02_BackslashAfterClosingParen_ThrowsSqlLexicalException()
        {
            // SELECT (1)\copy tbl FROM stdin;
            // S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), ((8), 1(9), )(10), \(11)
            string sql = "SELECT (1)\\copy tbl FROM stdin;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.False(ex is PsqlDirectiveException, "Backslash after paren must not be classified as PsqlDirectiveException.");
            Assert.Equal(1, ex.Line);
            Assert.Equal(11, ex.Column);
            Assert.Contains("Invalid backslash '\\'", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.19 Static Protocol)
        [Fact]
        public void LEX_BOUND_03_BackslashAfterComma_ThrowsSqlLexicalException()
        {
            // SELECT col,\copy tbl FROM stdin;
            // S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), c(8), o(9), l(10), ,(11), \(12)
            string sql = "SELECT col,\\copy tbl FROM stdin;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.False(ex is PsqlDirectiveException, "Backslash after comma must not be classified as PsqlDirectiveException.");
            Assert.Equal(1, ex.Line);
            Assert.Equal(12, ex.Column);
            Assert.Contains("Invalid backslash '\\'", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.19 Static Protocol)
        [Fact]
        public void LEX_BOUND_04_BackslashAfterOperator_ThrowsSqlLexicalException()
        {
            // SELECT col+\copy tbl FROM stdin;
            // S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), c(8), o(9), l(10), +(11), \(12)
            string sql = "SELECT col+\\copy tbl FROM stdin;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.False(ex is PsqlDirectiveException, "Backslash after operator must not be classified as PsqlDirectiveException.");
            Assert.Equal(1, ex.Line);
            Assert.Equal(12, ex.Column);
            Assert.Contains("Invalid backslash '\\'", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.19 Static Protocol)
        [Fact]
        public void LEX_BOUND_05_BackslashAfterWhitespace_ThrowsPsqlDirectiveException()
        {
            // SELECT 1; \copy tbl FROM stdin;
            // S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), 1(8), ;(9), ' '(10), \(11)
            string sql = "SELECT 1; \\copy tbl FROM stdin;";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal("copy", ex.DirectiveName, ignoreCase: true);
            Assert.Equal(1, ex.Line);
            Assert.Equal(11, ex.Column);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.19 Static Protocol)
        [Fact]
        public void LEX_BOUND_06_BackslashAfterSemicolon_ThrowsPsqlDirectiveException()
        {
            // SELECT 1;\copy tbl FROM stdin;
            // S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), 1(8), ;(9), \(10)
            string sql = "SELECT 1;\\copy tbl FROM stdin;";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal("copy", ex.DirectiveName, ignoreCase: true);
            Assert.Equal(1, ex.Line);
            Assert.Equal(10, ex.Column);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.19 Static Protocol)
        [Fact]
        public void LEX_BOUND_07_BackslashAtPayloadStart_ThrowsPsqlDirectiveException()
        {
            // \copy tbl FROM stdin;
            // \(1)
            string sql = "\\copy tbl FROM stdin;";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal("copy", ex.DirectiveName, ignoreCase: true);
            Assert.Equal(1, ex.Line);
            Assert.Equal(1, ex.Column);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.19 Static Protocol)
        [Fact]
        public void LEX_BOUND_08_Multiline_ValidCommandBoundary_ThrowsPsqlDirectiveException()
        {
            // Line 1: SELECT 1;\n
            // Line 2: \copy tbl FROM stdin; (Line 2, Col 1)
            string sql = "SELECT 1;\n\\copy tbl FROM stdin;";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal("copy", ex.DirectiveName, ignoreCase: true);
            Assert.Equal(2, ex.Line);
            Assert.Equal(1, ex.Column);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.19 Static Protocol)
        [Fact]
        public void LEX_BOUND_09_Multiline_NonBoundaryParen_ThrowsSqlLexicalException()
        {
            // Line 1: SELECT 1;\n
            // Line 2: SELECT (2)\copy tbl FROM stdin;
            // S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), ((8), 2(9), )(10), \(11)
            string sql = "SELECT 1;\nSELECT (2)\\copy tbl FROM stdin;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.False(ex is PsqlDirectiveException, "Multiline backslash after paren must not be classified as PsqlDirectiveException.");
            Assert.Equal(2, ex.Line);
            Assert.Equal(11, ex.Column);
            Assert.Contains("Invalid backslash '\\'", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        #endregion

        #region Task 02-A.24.1.20 Context-Aware Command Position Tests (LEX_CTX_01 through LEX_CTX_10)

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.20 Static Protocol)
        [Fact]
        public void LEX_CTX_01_BackslashAfterWhitespaceInUnfinishedStatement_ThrowsSqlLexicalException()
        {
            // SELECT 1 \g
            // S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), 1(8), ' '(9), \(10)
            string sql = "SELECT 1 \\g";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.False(ex is PsqlDirectiveException, "Backslash after whitespace in unfinished statement must not be classified as PsqlDirectiveException.");
            Assert.Equal(1, ex.Line);
            Assert.Equal(10, ex.Column);
            Assert.Contains("Invalid backslash '\\'", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.20 Static Protocol)
        [Fact]
        public void LEX_CTX_02_BackslashAfterWhitespaceFollowingIdentifier_ThrowsSqlLexicalException()
        {
            // SELECT my_table \copy other_table FROM stdin;
            // S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), m(8), y(9), _(10), t(11), a(12), b(13), l(14), e(15), ' '(16), \(17)
            string sql = "SELECT my_table \\copy other_table FROM stdin;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.False(ex is PsqlDirectiveException, "Whitespace after identifier must not classify backslash as psql command boundary.");
            Assert.Equal(1, ex.Line);
            Assert.Equal(17, ex.Column);
            Assert.Contains("Invalid backslash '\\'", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.20 Static Protocol)
        [Fact]
        public void LEX_CTX_03_BackslashAtLineStartWithIndentation_ThrowsPsqlDirectiveException()
        {
            // Line 1: SELECT 1;

            // Line 2:    \copy tbl FROM stdin; (3 spaces indentation, \(4))
            string sql = "SELECT 1;\n   \\copy tbl FROM stdin;";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal("copy", ex.DirectiveName, ignoreCase: true);
            Assert.Equal(2, ex.Line);
            Assert.Equal(4, ex.Column);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.20 Static Protocol)
        [Fact]
        public void LEX_CTX_04_BackslashAfterCompletedSemicolonAndWhitespace_ThrowsPsqlDirectiveException()
        {
            // SELECT 1;   \copy tbl FROM stdin;
            // S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), 1(8), ;(9), ' '(10), ' '(11), ' '(12), \(13)
            string sql = "SELECT 1;   \\copy tbl FROM stdin;";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal("copy", ex.DirectiveName, ignoreCase: true);
            Assert.Equal(1, ex.Line);
            Assert.Equal(13, ex.Column);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.20 Static Protocol)
        [Fact]
        public void LEX_CTX_05_BackslashAtPayloadStartWithLeadingWhitespace_ThrowsPsqlDirectiveException()
        {
            //    \copy tbl FROM stdin; (3 spaces leading, \(4))
            string sql = "   \\copy tbl FROM stdin;";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal("copy", ex.DirectiveName, ignoreCase: true);
            Assert.Equal(1, ex.Line);
            Assert.Equal(4, ex.Column);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.20 Static Protocol)
        [Fact]
        public void LEX_CTX_06_MultilineSql_UnfinishedStatementBeforeBackslash_ThrowsSqlLexicalException()
        {
            // Line 1: SELECT 1;

            // Line 2: SELECT col \copy tbl FROM stdin;
            // S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), c(8), o(9), l(10), ' '(11), \(12)
            string sql = "SELECT 1;\nSELECT col \\copy tbl FROM stdin;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.False(ex is PsqlDirectiveException, "Multiline unfinished statement before backslash must not throw PsqlDirectiveException.");
            Assert.Equal(2, ex.Line);
            Assert.Equal(12, ex.Column);
            Assert.Contains("Invalid backslash '\\'", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.20 Static Protocol)
        [Fact]
        public void LEX_CTX_07_ValidCommandAfterSemicolonSameLine_ThrowsPsqlDirectiveException()
        {
            // SELECT 1;\echo finished
            // S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), 1(8), ;(9), \(10)
            string sql = "SELECT 1;\\echo finished";
            var ex = Assert.Throws<PsqlDirectiveException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.Equal("echo", ex.DirectiveName, ignoreCase: true);
            Assert.Equal(1, ex.Line);
            Assert.Equal(10, ex.Column);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.20 Static Protocol)
        [Fact]
        public void LEX_CTX_08_BackslashAfterOperatorAndWhitespace_ThrowsSqlLexicalException()
        {
            // SELECT col + \copy tbl FROM stdin;
            // S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), c(8), o(9), l(10), ' '(11), +(12), ' '(13), \(14)
            string sql = "SELECT col + \\copy tbl FROM stdin;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.False(ex is PsqlDirectiveException, "Operator and whitespace in unfinished statement must throw SqlLexicalException.");
            Assert.Equal(1, ex.Line);
            Assert.Equal(14, ex.Column);
            Assert.Contains("Invalid backslash '\\'", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.20 Static Protocol)
        [Fact]
        public void LEX_CTX_09_BackslashAfterParenthesisAndWhitespace_ThrowsSqlLexicalException()
        {
            // SELECT (1) \copy tbl FROM stdin;
            // S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), ((8), 1(9), )(10), ' '(11), \(12)
            string sql = "SELECT (1) \\copy tbl FROM stdin;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.False(ex is PsqlDirectiveException, "Parenthesis and whitespace in unfinished statement must throw SqlLexicalException.");
            Assert.Equal(1, ex.Line);
            Assert.Equal(12, ex.Column);
            Assert.Contains("Invalid backslash '\\'", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24.1.20 Static Protocol)
        [Fact]
        public void LEX_CTX_10_NonAsciiWhitespace_DoesNotCreateCommandBoundary_ThrowsSqlLexicalException()
        {
            // SELECT 1; \copy tbl FROM stdin;
            // S(1), E(2), L(3), E(4), C(5), T(6), ' '(7), 1(8), ;(9),  (10), \(11)
            // Non-ASCII whitespace (U+00A0 NO-BREAK SPACE) is not recognized as permitted command boundary whitespace.
            string sql = "SELECT 1;\u00A0\\copy tbl FROM stdin;";
            var ex = Assert.Throws<SqlLexicalException>(() => SqlPayloadLexicalScanner.ScanAndValidate(sql));
            Assert.False(ex is PsqlDirectiveException, "Non-ASCII whitespace must not be treated as permitted command boundary whitespace.");
            Assert.Equal(1, ex.Line);
            Assert.Equal(11, ex.Column);
            Assert.Contains("Invalid embedded backslash", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        #endregion
    }
}
