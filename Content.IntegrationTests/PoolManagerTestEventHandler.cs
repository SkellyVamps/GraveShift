// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.IntegrationTests;

[SetUpFixture]
public sealed class PoolManagerTestEventHandler
{
    // This value is completely arbitrary.
    // GraveShift - same 20 minute default; slower machines can raise it with GRAVESHIFT_TEST_TIME_LIMIT_MINUTES.
    private static TimeSpan MaximumTotalTestingTimeLimit => TimeSpan.FromMinutes(
        int.TryParse(Environment.GetEnvironmentVariable("GRAVESHIFT_TEST_TIME_LIMIT_MINUTES"), out var minutes) && minutes > 0 ? minutes : 20);
    private static TimeSpan HardStopTimeLimit => MaximumTotalTestingTimeLimit.Add(TimeSpan.FromMinutes(1));

    [OneTimeSetUp]
    public void Setup()
    {
        PoolManager.Startup();
        // If the tests seem to be stuck, we try to end it semi-nicely
        _ = Task.Delay(MaximumTotalTestingTimeLimit).ContinueWith(_ =>
        {
            // This can and probably will cause server/client pairs to shut down MID test, and will lead to really confusing test failures.
            TestContext.Error.WriteLine($"\n\n{nameof(PoolManagerTestEventHandler)}: ERROR: Tests are taking too long. Shutting down all tests. This may lead to weird failures/exceptions.\n\n");
            PoolManager.Shutdown();
        });

        // If ending it nicely doesn't work within a minute, we do something a bit meaner.
        _ = Task.Delay(HardStopTimeLimit).ContinueWith(_ =>
        {
            var deathReport = PoolManager.DeathReport();
            Environment.FailFast($"Tests took way too ;\n Death Report:\n{deathReport}");
        });

        Assert.That(StartupErrorsTest.IsMinimalStartupSmokeFailed, Is.False);
    }

    [OneTimeTearDown]
    public void TearDown()
    {
        PoolManager.Shutdown();
    }
}
