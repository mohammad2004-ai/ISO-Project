// ==============================================================================
// ZU-ISO-System — Task 02-A: Definitive C# / Npgsql Database Hardening Runner
// Target Framework: .NET 8.0 / .NET 9.0 / .NET 10.0
// Dependencies: Npgsql (>= 8.0.0)
// Review Classification: REMEDIATED SOURCE (F03 FINAL)
// ==============================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace ZU.IsoSystem.Api.Infrastructure.Migrations
{
    public enum ExecutionOutcome
    {
        PreExecutionAborted,
        ConnectionOpenFailure,
        ConfirmedSuccess,
        ConfirmedSuccessWithDisposalWarning,
        DeterministicServerError,
        InFlightCallerCancelled_ExecutionOutcomeUnknown,
        InFlightUnattributedCancelled_ExecutionOutcomeUnknown,
        InFlightClientTimeout_ExecutionOutcomeUnknown,
        InFlightTransportFailure_ExecutionOutcomeUnknown,
        ExecutionOutcomeUnknown
    }

    public enum ExecutionPhase
    {
        None,
        Phase1_FileRead,
        Phase2_LexicalScan,
        Phase3_ConnectionOpen,
        Phase4_CommandExecution,
        Phase5_ResourceDisposal
    }

    /// <summary>
    /// Represents the public result of a database hardening script execution.
    /// Preserves outcome classification, failed phase, primary exception, disposal warnings,
    /// and explicit execution-began / commit-confirmed state flags.
    /// </summary>
    public sealed class HardeningExecutionResult
    {
        public ExecutionOutcome Outcome { get; }
        public ExecutionPhase FailedPhase { get; }
        public Exception? PrimaryException { get; }
        public IReadOnlyList<Exception> DisposalWarnings { get; }
        public bool CommandExecutionBegan { get; }
        public bool CommitConfirmed { get; }
        public bool HasDisposalWarnings => DisposalWarnings.Count > 0;

        public HardeningExecutionResult(
            ExecutionOutcome outcome,
            ExecutionPhase failedPhase,
            Exception? primaryException,
            IReadOnlyList<Exception>? disposalWarnings,
            bool commandExecutionBegan,
            bool commitConfirmed)
        {
            Outcome = outcome;
            FailedPhase = failedPhase;
            PrimaryException = primaryException;
            DisposalWarnings = disposalWarnings ?? Array.Empty<Exception>();
            CommandExecutionBegan = commandExecutionBegan;
            CommitConfirmed = commitConfirmed;
        }

        /// <summary>
        /// Validates that the hardening script completed and committed successfully.
        /// Throws the preserved primary exception if execution failed, or an InvalidOperationException.
        /// </summary>
        public void EnsureSuccess()
        {
            if (!CommitConfirmed)
            {
                if (PrimaryException != null)
                {
                    ExceptionDispatchInfo.Capture(PrimaryException).Throw();
                }

                throw new InvalidOperationException($"Hardening script execution failed with outcome {Outcome} in phase {FailedPhase}.");
            }
        }
    }

    /// <summary>
    /// Coordinates the execution of hardened pure-SQL migration and rollback scripts against PostgreSQL 18+.
    /// Enforces pre-execution lexical validation, timeout alignment, granular failure classification,
    /// explicit 5-phase boundaries, and strict adherence to out-of-band recovery protocols.
    /// </summary>
    public static class DatabaseHardeningRunner
    {
        // ======================================================================
        // Internal execution seams for deterministic unit testing
        // Defaults to standard production Npgsql invocations.
        // ======================================================================
        internal static Func<NpgsqlConnection, CancellationToken, Task> ConnectionOpener =
            (conn, token) => conn.OpenAsync(token);

        internal static Action<NpgsqlCommand> CommandConfigurator =
            cmd => { cmd.CommandTimeout = 60; };

        internal static Func<NpgsqlCommand, CancellationToken, Task<int>> CommandExecutor =
            (cmd, token) => cmd.ExecuteNonQueryAsync(token);

        internal static Func<IAsyncDisposable, ValueTask> AsyncDisposer =
            d => d.DisposeAsync();

        internal static void ResetTestSeams()
        {
            ConnectionOpener = (conn, token) => conn.OpenAsync(token);
            CommandConfigurator = cmd => { cmd.CommandTimeout = 60; };
            CommandExecutor = (cmd, token) => cmd.ExecuteNonQueryAsync(token);
            AsyncDisposer = d => d.DisposeAsync();
        }

        /// <summary>
        /// Executes the SQL hardening script at <paramref name="scriptPath"/> using the provided connection string.
        /// Returns a structured <see cref="HardeningExecutionResult"/> capturing truthful outcome state and diagnostics.
        /// </summary>
        /// <param name="connectionString">PostgreSQL connection string with appropriate DDL privileges.</param>
        /// <param name="scriptPath">Absolute or relative filesystem path to the SQL payload.</param>
        /// <param name="ct">Cancellation token for aborting execution.</param>
        public static async Task<HardeningExecutionResult> ExecuteHardeningScriptAsync(
            string connectionString,
            string scriptPath,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new ArgumentException("Connection string cannot be null or empty.", nameof(connectionString));

            if (!File.Exists(scriptPath))
                throw new FileNotFoundException($"Migration script file not found: {scriptPath}", scriptPath);

            // ==================================================================
            // PHASE 1: File Reading and Validation
            // ==================================================================
            string sqlPayload;
            try
            {
                sqlPayload = await File.ReadAllTextAsync(scriptPath, Encoding.UTF8, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException ex) when (ct.IsCancellationRequested)
            {
                Console.Error.WriteLine("[MIGRATION PHASE 1] Read aborted by caller cancellation token.");
                return new HardeningExecutionResult(ExecutionOutcome.PreExecutionAborted, ExecutionPhase.Phase1_FileRead, ex, null, false, false);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[MIGRATION PHASE 1] Failed to read script file: {ex.Message}");
                return new HardeningExecutionResult(ExecutionOutcome.PreExecutionAborted, ExecutionPhase.Phase1_FileRead, ex, null, false, false);
            }

            // ==================================================================
            // PHASE 2: Lexical Preflight Verification
            // ==================================================================
            try
            {
                SqlPayloadLexicalScanner.ScanAndValidate(sqlPayload);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[MIGRATION PHASE 2] Lexical preflight validation rejected payload: {ex.Message}");
                return new HardeningExecutionResult(ExecutionOutcome.PreExecutionAborted, ExecutionPhase.Phase2_LexicalScan, ex, null, false, false);
            }

            // ==================================================================
            // PHASE 3: Connection Construction and Opening
            // ==================================================================
            NpgsqlConnection? connection = null;
            var disposalWarnings = new List<Exception>();

            try
            {
                connection = new NpgsqlConnection(connectionString);
                connection.Notice += (sender, args) =>
                {
                    Console.WriteLine($"[POSTGRES NOTICE] {args.Notice.MessageText}");
                };

                await ConnectionOpener(connection, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException ex) when (ct.IsCancellationRequested)
            {
                Console.Error.WriteLine("[MIGRATION PHASE 3] Connection open cancelled by caller token.");
                if (connection != null)
                {
                    try { await AsyncDisposer(connection).ConfigureAwait(false); } catch (Exception dEx) { disposalWarnings.Add(dEx); }
                }
                return new HardeningExecutionResult(ExecutionOutcome.PreExecutionAborted, ExecutionPhase.Phase3_ConnectionOpen, ex, disposalWarnings, false, false);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[MIGRATION PHASE 3] Connection open failed: {ex.GetType().Name} - {ex.Message}");
                if (connection != null)
                {
                    try { await AsyncDisposer(connection).ConfigureAwait(false); } catch (Exception dEx) { disposalWarnings.Add(dEx); }
                }
                return new HardeningExecutionResult(ExecutionOutcome.ConnectionOpenFailure, ExecutionPhase.Phase3_ConnectionOpen, ex, disposalWarnings, false, false);
            }

            // ==================================================================
            // PHASE 4: SQL Command Execution (In-Flight Window)
            // ==================================================================
            NpgsqlCommand? cmd = null;
            Exception? primaryExecutionException = null;
            ExecutionOutcome outcome = ExecutionOutcome.ExecutionOutcomeUnknown;
            bool commandExecutionBegan = false;
            bool commitConfirmed = false;

            try
            {
                cmd = new NpgsqlCommand(sqlPayload, connection);

                // Command configuration (timeouts, statement parameters)
                // If configuration fails, commandExecutionBegan remains false.
                CommandConfigurator(cmd);

                // Truthful Initiation Boundary: commandExecutionBegan is set strictly immediately
                // before invoking CommandExecutor (ExecuteNonQueryAsync).
                // It indicates that the application has entered the execution invocation boundary.
                // It MUST NOT claim that bytes were physically transmitted, received by PostgreSQL,
                // or that PostgreSQL began executing the command.
                commandExecutionBegan = true;

                await CommandExecutor(cmd, ct).ConfigureAwait(false);
                commitConfirmed = true;
                outcome = ExecutionOutcome.ConfirmedSuccess;
                Console.WriteLine("EXECUTION SUCCESS: Hardened database script executed and committed successfully.");
            }
            catch (PostgresException ex)
            {
                primaryExecutionException = ex;

                // Check caller cancellation context before categorizing 57014
                if (ex.SqlState == "57014" && ct.IsCancellationRequested)
                {
                    outcome = ExecutionOutcome.InFlightCallerCancelled_ExecutionOutcomeUnknown;
                    Console.Error.WriteLine("[MIGRATION IN-FLIGHT CANCEL] Execution was cancelled by caller token while server was executing query. Server outcome unknown.");
                }
                else
                {
                    outcome = ExecutionOutcome.DeterministicServerError;

                    switch (ex.SqlState)
                    {
                        case "55P03":
                            Console.Error.WriteLine($"[MIGRATION LOCK TIMEOUT - 55P03] Lock acquisition threshold (3s) exceeded. Detail: {ex.MessageText}");
                            break;
                        case "57014":
                            // Attribution Note: 57014 proves server-side query cancellation.
                            // It indicates the query was aborted on the server (e.g. statement_timeout 15s, pg_cancel_backend(), or server abort).
                            // Exact timeout attribution cannot be proven by SQLSTATE alone without external logs.
                            Console.Error.WriteLine($"[MIGRATION QUERY CANCELED - 57014] Server reported query cancellation (57014). Detail: {ex.MessageText}");
                            break;
                        case "P0001":
                            Console.Error.WriteLine($"[MIGRATION ASSERTION FAILED - P0001] Precondition or manifest assertion failed. Detail: {ex.MessageText}");
                            break;
                        default:
                            Console.Error.WriteLine($"[MIGRATION SERVER ERROR - {ex.SqlState}] Detail: {ex.MessageText}");
                            break;
                    }
                }
            }
            catch (OperationCanceledException ex) when (ct.IsCancellationRequested)
            {
                primaryExecutionException = ex;
                outcome = ExecutionOutcome.InFlightCallerCancelled_ExecutionOutcomeUnknown;
                Console.Error.WriteLine("[MIGRATION IN-FLIGHT CANCEL] Execution cancelled by caller token. Server outcome unknown.");
            }
            catch (OperationCanceledException ex)
            {
                primaryExecutionException = ex;
                outcome = ExecutionOutcome.InFlightUnattributedCancelled_ExecutionOutcomeUnknown;
                Console.Error.WriteLine("[MIGRATION IN-FLIGHT CANCEL] Execution cancelled by unattributed token. Server outcome unknown.");
            }
            catch (Exception ex) when (ex is TimeoutException || (ex is NpgsqlException nex && nex.InnerException is TimeoutException))
            {
                primaryExecutionException = ex;
                outcome = ExecutionOutcome.InFlightClientTimeout_ExecutionOutcomeUnknown;
                Console.Error.WriteLine($"[MIGRATION IN-FLIGHT TIMEOUT] Client CommandTimeout (60s) expired during execution. Server outcome unknown. Detail: {ex.Message}");
            }
            catch (Exception ex) when (ex is NpgsqlException || ex is IOException || ex is SocketException)
            {
                primaryExecutionException = ex;
                outcome = ExecutionOutcome.InFlightTransportFailure_ExecutionOutcomeUnknown;
                Console.Error.WriteLine($"[MIGRATION IN-FLIGHT TRANSPORT FAILURE] Network drop or socket disconnect. Server outcome unknown. Detail: {ex.GetType().Name} - {ex.Message}");
            }
            catch (Exception ex)
            {
                primaryExecutionException = ex;
                outcome = ExecutionOutcome.ExecutionOutcomeUnknown;
                Console.Error.WriteLine($"[MIGRATION UNEXPECTED ERROR] Unhandled execution exception: {ex.GetType().Name} - {ex.Message}");
            }
            finally
            {
                // ==============================================================
                // PHASE 5: Guarded Non-Masking Disposal Lifecycle
                // ==============================================================
                if (cmd != null)
                {
                    try
                    {
                        await AsyncDisposer(cmd).ConfigureAwait(false);
                    }
                    catch (Exception dEx)
                    {
                        disposalWarnings.Add(dEx);
                        Console.Error.WriteLine($"[DISPOSAL WARNING] Command disposal threw exception: {dEx.Message}");
                    }
                }

                if (connection != null)
                {
                    try
                    {
                        await AsyncDisposer(connection).ConfigureAwait(false);
                    }
                    catch (Exception dEx)
                    {
                        disposalWarnings.Add(dEx);
                        Console.Error.WriteLine($"[DISPOSAL WARNING] Connection disposal threw exception: {dEx.Message}");
                    }
                }
            }

            // Disposal warnings do not mask execution failure or transform failed execution into success
            if (commitConfirmed && disposalWarnings.Count > 0)
            {
                outcome = ExecutionOutcome.ConfirmedSuccessWithDisposalWarning;
            }

            if (outcome == ExecutionOutcome.InFlightCallerCancelled_ExecutionOutcomeUnknown ||
                outcome == ExecutionOutcome.InFlightUnattributedCancelled_ExecutionOutcomeUnknown ||
                outcome == ExecutionOutcome.InFlightClientTimeout_ExecutionOutcomeUnknown ||
                outcome == ExecutionOutcome.InFlightTransportFailure_ExecutionOutcomeUnknown)
            {
                Console.Error.WriteLine(
                    "[CRITICAL SAFETY PROTOCOL] Automatic retry is STRICTLY PROHIBITED. " +
                    "The system state is indeterminate. An out-of-band catalog probe (public.fn_adv39_evaluate_system_recovery_state) " +
                    "must be executed before deciding next steps.");
            }

            return new HardeningExecutionResult(
                outcome,
                commitConfirmed ? ExecutionPhase.None : ExecutionPhase.Phase4_CommandExecution,
                primaryExecutionException,
                disposalWarnings,
                commandExecutionBegan,
                commitConfirmed);
        }
    }
}
