/*
 * MIT License
 *
 * Copyright (c) Microsoft Corporation.
 *
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and / or sell
 * copies of the Software, and to permit persons to whom the Software is
 * furnished to do so, subject to the following conditions:
 *
 * The above copyright notice and this permission notice shall be included in all
 * copies or substantial portions of the Software.
 *
 * THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
 * IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
 * FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
 * AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
 * LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
 * OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
 * SOFTWARE.
 */

using System.Diagnostics;
using System.Reflection;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Commands;

// Run all tests in sequence
[assembly: LevelOfParallelism(1)]
[assembly: Parallelizable(ParallelScope.Fixtures)]

namespace Microsoft.Playwright.Tests.Fixtures;

/// <summary>
/// The test attribute of a class that derives from <see cref="UpstreamPlaywrightTest"/>:
/// <see cref="UpstreamTestAttribute"/> for the port of an upstream test, <see cref="DotNetTestAttribute"/>
/// for a test that the upstream registry does not have. It has the timeout of the test, which
/// <c>Info.Slow()</c> and <c>Info.SetTimeout()</c> change, and the retries on CI.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public abstract class HarnessTestAttribute : TestAttribute, IApplyToTest, IRepeatTest
{
    public new void ApplyToTest(Test test)
    {
        base.ApplyToTest(test);
        // The tests of a class run in the order of the source, which is the upstream order.
        test.Properties.Set(PropertyNames.Order, test.Method.MethodInfo.MetadataToken & 0xFFFFFF);
        Apply(test);
    }

    /// <summary>
    /// NUnit puts the command of <see cref="IRepeatTest"/> around the one that makes the instance of the
    /// test class, so every try of a test has an instance of its own.
    /// </summary>
    public TestCommand Wrap(TestCommand command)
    {
        // Info.Slow() and Info.SetTimeout() change the timeout while the test runs.
        command = new TimeoutCommand(command, () =>
        {
            var timeout = (TestExecutionContext.CurrentContext.TestObject as UpstreamPlaywrightTest)?.Info?.Timeout ?? Env.Timeout;
            return timeout <= 0 || Debugger.IsAttached ? int.MaxValue : timeout;
        });
        if (Env.CI)
        {
            command = new RetryCommand(command, 3);
        }
        return new AbandonedTasksCommand(command);
    }

    protected virtual void Apply(Test test)
    {
    }

    /// <summary>
    /// A test that subscribes to <see cref="TaskScheduler.UnobservedTaskException"/> fails on the exception
    /// of a task that nobody awaited, when the task is collected. A task that this test abandoned, for
    /// example a call that was pending when the test timed out, is collected here, so that it does not
    /// fail such a test later.
    /// </summary>
    private sealed class AbandonedTasksCommand(TestCommand innerCommand) : DelegatingTestCommand(innerCommand)
    {
        public override TestResult Execute(TestExecutionContext context)
        {
            EventHandler<UnobservedTaskExceptionEventArgs> observe = (_, e) => e.SetObserved();
            TaskScheduler.UnobservedTaskException += observe;
            try
            {
                return innerCommand.Execute(context);
            }
            finally
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                TaskScheduler.UnobservedTaskException -= observe;
            }
        }
    }

    // RetryAttribute.RetryCommand only retries AssertionException but we want to retry all exceptions. See
    // https://github.com/nunit/nunit/issues/1388#issuecomment-2574970271
    private sealed class RetryCommand(TestCommand innerCommand, int retryCount) : DelegatingTestCommand(innerCommand)
    {
        private readonly int _retryCount = retryCount;

        public override TestResult Execute(TestExecutionContext context)
        {
            int tryCount = 0;
            bool isPassed = false;

            while (tryCount < _retryCount)
            {
                try
                {
                    innerCommand.Execute(context);
                    if (context.CurrentResult.ResultState == ResultState.Success || context.CurrentResult.ResultState == ResultState.Skipped || context.CurrentResult.ResultState == ResultState.Ignored)
                    {
                        isPassed = true;
                        break;
                    }
                }
                catch (Exception)
                {
                    // Ignore the exception
                }

                tryCount++;
                if (tryCount < _retryCount)
                {
                    // Reset only if there will be another retry
                    context.CurrentResult = context.CurrentTest.MakeTestResult();
                }

            }

            LogFinalOutcome(context.CurrentResult, tryCount == 0, isPassed);

            return context.CurrentResult;
        }

        private void LogFinalOutcome(TestResult result, bool firstAttempt, bool isPassed)
        {
            if (!firstAttempt)
            {
                Console.Error.WriteLine($"WARNING: Test {result.FullName} needed {_retryCount} retries and {(isPassed ? "passed" : "failed")}");
            }
        }
    }

    private sealed class TimeoutCommand : BeforeAndAfterTestCommand
    {
        private readonly Func<int> _timeout;

        public TimeoutCommand(TestCommand innerCommand, Func<int> timeout) : base(innerCommand)
        {
            _timeout = timeout;
        }

        public override TestResult Execute(TestExecutionContext context)
        {
            try
            {
                using (new TestExecutionContext.IsolatedContext())
                {
                    // An instance per test case is made by the inner command, in this context.
                    var isolatedContext = TestExecutionContext.CurrentContext;
                    var testExecution = Task.Run(() => innerCommand.Execute(isolatedContext));
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    var timedOut = false;
                    while (!timedOut && Task.WaitAny([testExecution], 100) == -1)
                    {
                        timedOut = clock.ElapsedMilliseconds >= _timeout();
                    }

                    if (timedOut)
                    {
                        context.CurrentResult.SetResult(
                            ResultState.Failure,
                            $"Test exceeded Timeout value of {_timeout()}ms");
                        // When the timeout is reached the TearDown methods are not called. This is a best-effort
                        // attempt to call them and close the browser / http server.
                        foreach (var tearDown in GetHackyTearDownMethods(isolatedContext))
                        {
                            tearDown();
                        }
                    }
                    else
                    {
                        context.CurrentResult = testExecution.GetAwaiter().GetResult();
                    }
                }
            }
            catch (Exception exception)
            {
                context.CurrentResult.RecordException(exception, FailureSite.Test);
            }

            return context.CurrentResult;
        }

        private Action[] GetHackyTearDownMethods(TestExecutionContext context)
        {
            var methods = new List<Action>();
            foreach (var method in new string[] { "WorkerTeardown", "BrowserTearDown" })
            {
                var methodFun = context.CurrentTest.Method.MethodInfo.DeclaringType
                    .GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (methodFun != null)
                {
                    methods.Add(() =>
                    {
                        var maybeTask = methodFun.Invoke(context.TestObject, null);
                        if (maybeTask is Task task)
                        {
                            task.GetAwaiter().GetResult();
                        }
                    });
                }
            }
            return methods.ToArray();
        }
    }
}
