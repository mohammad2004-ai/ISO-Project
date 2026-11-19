// ==============================================================================
// ZU-ISO-System - Task 02-A: Database Hardening Runner Automated Unit Tests
// Target Framework: .NET 8.0 / .NET 9.0 / .NET 10.0
// Test Framework: xUnit (v2.9.3+)
// Review Classification: REMEDIATED TEST SUITE (F03 FINAL)
// ==============================================================================

using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using Xunit;
using ZU.IsoSystem.Api.Infrastructure.Migrations;

namespace ZU.IsoSystem.Api.Tests.Infrastructure.Migrations
{
    /// <summary>
    /// Unit test suite for <see cref="DatabaseHardeningRunner"/> and <see cref="HardeningExecutionResult"/>.
    /// Exercises production execution via <see cref="DatabaseHardeningRunner.ExecuteHardeningScriptAsync"/>
    /// using internal execution seams to guarantee deterministic isolation without requiring live network sockets.
    /// Covers all 14 required failure and success scenarios from Task 02-A.24 Section 3.5.
    /// </summary>
    public class DatabaseHardeningRunnerTests
    {
        private static string CreateValidTempScript()
        {
            string path = Path.GetTempFileName();
            File.WriteAllText(path, "SELECT 1;");
            return path;
        }

        // ----------------------------------------------------------------------
        // Scenario 1: Missing Script
        // ----------------------------------------------------------------------
        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public async Task RUNNER_01_MissingScript_ThrowsFileNotFoundException()
        {
            string fakePath = Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}.sql");
            await Assert.ThrowsAsync<FileNotFoundException>(() =>
                DatabaseHardeningRunner.ExecuteHardeningScriptAsync("Host=localhost;Database=test", fakePath));
        }

        // ----------------------------------------------------------------------
        // Scenario 2: Lexical Preflight Rejection
        // ----------------------------------------------------------------------
        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public async Task RUNNER_02_LexicalPreflightRejection_ReturnsPreExecutionAborted()
        {
            string tempScript = Path.GetTempFileName();
            try
            {
                // Script contains prohibited psql directive \copy
                await File.WriteAllTextAsync(tempScript, "\\copy audits FROM stdin;\nSELECT 1;");

                var result = await DatabaseHardeningRunner.ExecuteHardeningScriptAsync(
                    "Host=localhost;Database=test",
                    tempScript);

                Assert.Equal(ExecutionOutcome.PreExecutionAborted, result.Outcome);
                Assert.Equal(ExecutionPhase.Phase2_LexicalScan, result.FailedPhase);
                Assert.False(result.CommandExecutionBegan);
                Assert.False(result.CommitConfirmed);
                Assert.NotNull(result.PrimaryException);
                Assert.IsType<PsqlDirectiveException>(result.PrimaryException);
            }
            finally
            {
                if (File.Exists(tempScript))
                    File.Delete(tempScript);
            }
        }

        // ----------------------------------------------------------------------
        // Scenario 3: Pre-cancelled Caller Token
        // ----------------------------------------------------------------------
        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public async Task RUNNER_03_PreCancelledCallerToken_ReturnsPreExecutionAborted()
        {
            string tempScript = CreateValidTempScript();
            try
            {
                using var cts = new CancellationTokenSource();
                cts.Cancel();

                var result = await DatabaseHardeningRunner.ExecuteHardeningScriptAsync(
                    "Host=localhost;Database=test",
                    tempScript,
                    cts.Token);

                Assert.Equal(ExecutionOutcome.PreExecutionAborted, result.Outcome);
                Assert.Equal(ExecutionPhase.Phase1_FileRead, result.FailedPhase);
                Assert.False(result.CommandExecutionBegan);
                Assert.False(result.CommitConfirmed);
                Assert.NotNull(result.PrimaryException);
                Assert.IsAssignableFrom<OperationCanceledException>(result.PrimaryException);
            }
            finally
            {
                if (File.Exists(tempScript))
                    File.Delete(tempScript);
            }
        }

        // ----------------------------------------------------------------------
        // Scenario 4: Connection-Open Failure
        // ----------------------------------------------------------------------
        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public async Task RUNNER_04_ConnectionOpenFailure_ReturnsConnectionOpenFailure()
        {
            string tempScript = CreateValidTempScript();
            try
            {
                DatabaseHardeningRunner.ConnectionOpener = (conn, ct) =>
                    Task.FromException(new NpgsqlException("Simulated socket connection refusal"));

                var result = await DatabaseHardeningRunner.ExecuteHardeningScriptAsync(
                    "Host=localhost;Database=test",
                    tempScript);

                Assert.Equal(ExecutionOutcome.ConnectionOpenFailure, result.Outcome);
                Assert.Equal(ExecutionPhase.Phase3_ConnectionOpen, result.FailedPhase);
                Assert.False(result.CommandExecutionBegan);
                Assert.False(result.CommitConfirmed);
                Assert.NotNull(result.PrimaryException);
                Assert.IsType<NpgsqlException>(result.PrimaryException);
            }
            finally
            {
                DatabaseHardeningRunner.ResetTestSeams();
                if (File.Exists(tempScript))
                    File.Delete(tempScript);
            }
        }

        // ----------------------------------------------------------------------
        // Scenario 5: Command Construction/Configuration Failure
        // ----------------------------------------------------------------------
        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public async Task RUNNER_05_CommandConfigurationFailure_ReturnsOutcomeUnknown_CommandBeganFalse()
        {
            string tempScript = CreateValidTempScript();
            try
            {
                DatabaseHardeningRunner.ConnectionOpener = (conn, ct) => Task.CompletedTask;
                DatabaseHardeningRunner.CommandConfigurator = cmd =>
                    throw new InvalidOperationException("Simulated command configuration failure");

                var result = await DatabaseHardeningRunner.ExecuteHardeningScriptAsync(
                    "Host=localhost;Database=test",
                    tempScript);

                Assert.Equal(ExecutionOutcome.ExecutionOutcomeUnknown, result.Outcome);
                Assert.Equal(ExecutionPhase.Phase4_CommandExecution, result.FailedPhase);
                // Truthful boundary: command configuration failed before invocation, so flag must remain false
                Assert.False(result.CommandExecutionBegan);
                Assert.False(result.CommitConfirmed);
                Assert.NotNull(result.PrimaryException);
                Assert.IsType<InvalidOperationException>(result.PrimaryException);
            }
            finally
            {
                DatabaseHardeningRunner.ResetTestSeams();
                if (File.Exists(tempScript))
                    File.Delete(tempScript);
            }
        }

        // ----------------------------------------------------------------------
        // Scenario 6: SQLSTATE 57014 with Caller Cancellation Signaled
        // ----------------------------------------------------------------------
        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public async Task RUNNER_06_SqlState57014_WithCallerCancellation_ReturnsInFlightCallerCancelled()
        {
            string tempScript = CreateValidTempScript();
            using var cts = new CancellationTokenSource();
            try
            {
                DatabaseHardeningRunner.ConnectionOpener = (conn, ct) => Task.CompletedTask;
                DatabaseHardeningRunner.CommandExecutor = (cmd, ct) =>
                {
                    cts.Cancel();
                    throw new PostgresException("canceling statement due to user request", "ERROR", "ERROR", "57014");
                };

                var result = await DatabaseHardeningRunner.ExecuteHardeningScriptAsync(
                    "Host=localhost;Database=test",
                    tempScript,
                    cts.Token);

                Assert.Equal(ExecutionOutcome.InFlightCallerCancelled_ExecutionOutcomeUnknown, result.Outcome);
                Assert.Equal(ExecutionPhase.Phase4_CommandExecution, result.FailedPhase);
                Assert.True(result.CommandExecutionBegan);
                Assert.False(result.CommitConfirmed);
                Assert.NotNull(result.PrimaryException);
                Assert.IsType<PostgresException>(result.PrimaryException);
                Assert.Equal("57014", ((PostgresException)result.PrimaryException).SqlState);
            }
            finally
            {
                DatabaseHardeningRunner.ResetTestSeams();
                if (File.Exists(tempScript))
                    File.Delete(tempScript);
            }
        }

        // ----------------------------------------------------------------------
        // Scenario 7: SQLSTATE 57014 without Caller Cancellation Signaled
        // ----------------------------------------------------------------------
        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public async Task RUNNER_07_SqlState57014_WithoutCallerCancellation_ReturnsDeterministicServerError()
        {
            string tempScript = CreateValidTempScript();
            try
            {
                DatabaseHardeningRunner.ConnectionOpener = (conn, ct) => Task.CompletedTask;
                DatabaseHardeningRunner.CommandExecutor = (cmd, ct) =>
                    throw new PostgresException("canceling statement due to statement timeout", "ERROR", "ERROR", "57014");

                var result = await DatabaseHardeningRunner.ExecuteHardeningScriptAsync(
                    "Host=localhost;Database=test",
                    tempScript,
                    CancellationToken.None);

                Assert.Equal(ExecutionOutcome.DeterministicServerError, result.Outcome);
                Assert.Equal(ExecutionPhase.Phase4_CommandExecution, result.FailedPhase);
                Assert.True(result.CommandExecutionBegan);
                Assert.False(result.CommitConfirmed);
                Assert.NotNull(result.PrimaryException);
                Assert.IsType<PostgresException>(result.PrimaryException);
                Assert.Equal("57014", ((PostgresException)result.PrimaryException).SqlState);
            }
            finally
            {
                DatabaseHardeningRunner.ResetTestSeams();
                if (File.Exists(tempScript))
                    File.Delete(tempScript);
            }
        }

        // ----------------------------------------------------------------------
        // Scenario 8: Client Timeout Classification
        // ----------------------------------------------------------------------
        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public async Task RUNNER_08_ClientTimeout_ReturnsInFlightClientTimeout()
        {
            string tempScript = CreateValidTempScript();
            try
            {
                DatabaseHardeningRunner.ConnectionOpener = (conn, ct) => Task.CompletedTask;
                DatabaseHardeningRunner.CommandExecutor = (cmd, ct) =>
                    throw new NpgsqlException("Command timeout expired", new TimeoutException("The operation has timed out."));

                var result = await DatabaseHardeningRunner.ExecuteHardeningScriptAsync(
                    "Host=localhost;Database=test",
                    tempScript);

                Assert.Equal(ExecutionOutcome.InFlightClientTimeout_ExecutionOutcomeUnknown, result.Outcome);
                Assert.Equal(ExecutionPhase.Phase4_CommandExecution, result.FailedPhase);
                Assert.True(result.CommandExecutionBegan);
                Assert.False(result.CommitConfirmed);
                Assert.NotNull(result.PrimaryException);
                Assert.IsType<NpgsqlException>(result.PrimaryException);
                Assert.IsType<TimeoutException>(result.PrimaryException.InnerException);
            }
            finally
            {
                DatabaseHardeningRunner.ResetTestSeams();
                if (File.Exists(tempScript))
                    File.Delete(tempScript);
            }
        }

        // ----------------------------------------------------------------------
        // Scenario 9: Transport Failure Classification
        // ----------------------------------------------------------------------
        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public async Task RUNNER_09_TransportFailure_ReturnsInFlightTransportFailure()
        {
            string tempScript = CreateValidTempScript();
            try
            {
                DatabaseHardeningRunner.ConnectionOpener = (conn, ct) => Task.CompletedTask;
                DatabaseHardeningRunner.CommandExecutor = (cmd, ct) =>
                    throw new IOException("Socket connection reset by peer", new SocketException((int)SocketError.ConnectionReset));

                var result = await DatabaseHardeningRunner.ExecuteHardeningScriptAsync(
                    "Host=localhost;Database=test",
                    tempScript);

                Assert.Equal(ExecutionOutcome.InFlightTransportFailure_ExecutionOutcomeUnknown, result.Outcome);
                Assert.Equal(ExecutionPhase.Phase4_CommandExecution, result.FailedPhase);
                Assert.True(result.CommandExecutionBegan);
                Assert.False(result.CommitConfirmed);
                Assert.NotNull(result.PrimaryException);
                Assert.IsType<IOException>(result.PrimaryException);
            }
            finally
            {
                DatabaseHardeningRunner.ResetTestSeams();
                if (File.Exists(tempScript))
                    File.Delete(tempScript);
            }
        }

        // ----------------------------------------------------------------------
        // Scenario 10: Unexpected Execution Exception
        // ----------------------------------------------------------------------
        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public async Task RUNNER_10_UnexpectedExecutionException_ReturnsExecutionOutcomeUnknown()
        {
            string tempScript = CreateValidTempScript();
            try
            {
                DatabaseHardeningRunner.ConnectionOpener = (conn, ct) => Task.CompletedTask;
                DatabaseHardeningRunner.CommandExecutor = (cmd, ct) =>
                    throw new OutOfMemoryException("Simulated unexpected process memory fault");

                var result = await DatabaseHardeningRunner.ExecuteHardeningScriptAsync(
                    "Host=localhost;Database=test",
                    tempScript);

                Assert.Equal(ExecutionOutcome.ExecutionOutcomeUnknown, result.Outcome);
                Assert.Equal(ExecutionPhase.Phase4_CommandExecution, result.FailedPhase);
                Assert.True(result.CommandExecutionBegan);
                Assert.False(result.CommitConfirmed);
                Assert.NotNull(result.PrimaryException);
                Assert.IsType<OutOfMemoryException>(result.PrimaryException);
            }
            finally
            {
                DatabaseHardeningRunner.ResetTestSeams();
                if (File.Exists(tempScript))
                    File.Delete(tempScript);
            }
        }

        // ----------------------------------------------------------------------
        // Scenario 11: Command Disposal Warning
        // ----------------------------------------------------------------------
        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public async Task RUNNER_11_CommandDisposalWarning_OnSuccess_ReturnsConfirmedSuccessWithDisposalWarning()
        {
            string tempScript = CreateValidTempScript();
            try
            {
                DatabaseHardeningRunner.ConnectionOpener = (conn, ct) => Task.CompletedTask;
                DatabaseHardeningRunner.CommandExecutor = (cmd, ct) => Task.FromResult(1);
                DatabaseHardeningRunner.AsyncDisposer = d =>
                {
                    if (d is NpgsqlCommand)
                        throw new Exception("Command disposal warning");
                    return ValueTask.CompletedTask;
                };

                var result = await DatabaseHardeningRunner.ExecuteHardeningScriptAsync(
                    "Host=localhost;Database=test",
                    tempScript);

                Assert.Equal(ExecutionOutcome.ConfirmedSuccessWithDisposalWarning, result.Outcome);
                Assert.Equal(ExecutionPhase.None, result.FailedPhase);
                Assert.True(result.CommandExecutionBegan);
                Assert.True(result.CommitConfirmed);
                Assert.True(result.HasDisposalWarnings);
                Assert.Single(result.DisposalWarnings);
                Assert.Equal("Command disposal warning", result.DisposalWarnings[0].Message);
            }
            finally
            {
                DatabaseHardeningRunner.ResetTestSeams();
                if (File.Exists(tempScript))
                    File.Delete(tempScript);
            }
        }

        // ----------------------------------------------------------------------
        // Scenario 12: Connection Disposal Warning
        // ----------------------------------------------------------------------
        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public async Task RUNNER_12_ConnectionDisposalWarning_OnSuccess_ReturnsConfirmedSuccessWithDisposalWarning()
        {
            string tempScript = CreateValidTempScript();
            try
            {
                DatabaseHardeningRunner.ConnectionOpener = (conn, ct) => Task.CompletedTask;
                DatabaseHardeningRunner.CommandExecutor = (cmd, ct) => Task.FromResult(1);
                DatabaseHardeningRunner.AsyncDisposer = d =>
                {
                    if (d is NpgsqlConnection)
                        throw new Exception("Connection socket pool release warning");
                    return ValueTask.CompletedTask;
                };

                var result = await DatabaseHardeningRunner.ExecuteHardeningScriptAsync(
                    "Host=localhost;Database=test",
                    tempScript);

                Assert.Equal(ExecutionOutcome.ConfirmedSuccessWithDisposalWarning, result.Outcome);
                Assert.Equal(ExecutionPhase.None, result.FailedPhase);
                Assert.True(result.CommandExecutionBegan);
                Assert.True(result.CommitConfirmed);
                Assert.True(result.HasDisposalWarnings);
                Assert.Single(result.DisposalWarnings);
                Assert.Equal("Connection socket pool release warning", result.DisposalWarnings[0].Message);
            }
            finally
            {
                DatabaseHardeningRunner.ResetTestSeams();
                if (File.Exists(tempScript))
                    File.Delete(tempScript);
            }
        }

        // ----------------------------------------------------------------------
        // Scenario 13: Preservation of Primary Exception when Disposal Also Fails
        // ----------------------------------------------------------------------
        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public async Task RUNNER_13_PrimaryExceptionPreserved_WhenDisposalAlsoFails()
        {
            string tempScript = CreateValidTempScript();
            try
            {
                DatabaseHardeningRunner.ConnectionOpener = (conn, ct) => Task.CompletedTask;
                DatabaseHardeningRunner.CommandExecutor = (cmd, ct) =>
                    throw new PostgresException("Unique violation", "ERROR", "ERROR", "23505");
                DatabaseHardeningRunner.AsyncDisposer = d =>
                    throw new Exception("Secondary disposal failure");

                var result = await DatabaseHardeningRunner.ExecuteHardeningScriptAsync(
                    "Host=localhost;Database=test",
                    tempScript);

                // Primary error is NOT masked by disposal error
                Assert.Equal(ExecutionOutcome.DeterministicServerError, result.Outcome);
                Assert.Equal(ExecutionPhase.Phase4_CommandExecution, result.FailedPhase);
                Assert.True(result.CommandExecutionBegan);
                Assert.False(result.CommitConfirmed);
                Assert.NotNull(result.PrimaryException);
                Assert.IsType<PostgresException>(result.PrimaryException);
                Assert.Equal("23505", ((PostgresException)result.PrimaryException).SqlState);

                // Disposal exceptions are recorded separately as warnings
                Assert.True(result.HasDisposalWarnings);
                Assert.Equal(2, result.DisposalWarnings.Count); // Both command and connection disposal were attempted
            }
            finally
            {
                DatabaseHardeningRunner.ResetTestSeams();
                if (File.Exists(tempScript))
                    File.Delete(tempScript);
            }
        }

        // ----------------------------------------------------------------------
        // Scenario 14: Confirmed-Success Result Semantics and EnsureSuccess
        // ----------------------------------------------------------------------
        // STATUS: ADDED BUT NOT EXECUTED (Task 02-A.24 Static Protocol)
        [Fact]
        public async Task RUNNER_14_ConfirmedSuccess_SemanticsAndEnsureSuccess()
        {
            string tempScript = CreateValidTempScript();
            try
            {
                DatabaseHardeningRunner.ConnectionOpener = (conn, ct) => Task.CompletedTask;
                DatabaseHardeningRunner.CommandExecutor = (cmd, ct) => Task.FromResult(1);

                var result = await DatabaseHardeningRunner.ExecuteHardeningScriptAsync(
                    "Host=localhost;Database=test",
                    tempScript);

                Assert.Equal(ExecutionOutcome.ConfirmedSuccess, result.Outcome);
                Assert.Equal(ExecutionPhase.None, result.FailedPhase);
                Assert.True(result.CommandExecutionBegan);
                Assert.True(result.CommitConfirmed);
                Assert.Null(result.PrimaryException);
                Assert.False(result.HasDisposalWarnings);

                // EnsureSuccess should not throw on confirmed success
                result.EnsureSuccess();
            }
            finally
            {
                DatabaseHardeningRunner.ResetTestSeams();
                if (File.Exists(tempScript))
                    File.Delete(tempScript);
            }
        }
    }
}
