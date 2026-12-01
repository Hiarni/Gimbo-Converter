using System.Reflection;
using Xunit.Abstractions;
using Xunit.Sdk;

[assembly: TestFramework("FilmKonverter.Core.Tests.TestRunCleanup", "FilmKonverter.Core.Tests")]

namespace FilmKonverter.Core.Tests;

/// <summary>
/// xUnit-Testrahmen wie üblich, räumt aber nach dem letzten Test den Lauf-Ordner weg – noch bevor xUnit das Ende meldet.
/// Nötig, weil der Testlauf (vstest) den Testprozess gleich nach dieser Meldung beendet; ProcessExit und Dispose kämen zu spät.
/// </summary>
public sealed class TestRunCleanup(IMessageSink sink) : XunitTestFramework(sink)
{
    protected override ITestFrameworkExecutor CreateExecutor(AssemblyName assemblyName) =>
        new Executor(assemblyName, SourceInformationProvider, DiagnosticMessageSink);

    private sealed class Executor(AssemblyName name, ISourceInformationProvider info, IMessageSink sink)
        : XunitTestFrameworkExecutor(name, info, sink)
    {
        protected override async void RunTestCases(IEnumerable<IXunitTestCase> testCases, IMessageSink executionMessageSink, ITestFrameworkExecutionOptions executionOptions)
        {
            using var runner = new Runner(TestAssembly, testCases, DiagnosticMessageSink, executionMessageSink, executionOptions);
            await runner.RunAsync();
        }
    }

    private sealed class Runner(ITestAssembly assembly, IEnumerable<IXunitTestCase> testCases, IMessageSink diagnostics, IMessageSink execution, ITestFrameworkExecutionOptions options)
        : XunitTestAssemblyRunner(assembly, testCases, diagnostics, execution, options)
    {
        protected override async Task BeforeTestAssemblyFinishedAsync()
        {
            await base.BeforeTestAssemblyFinishedAsync();
            TestTemp.DeleteRun();
        }
    }
}
