using PuppeteerSharp;

namespace Glimpse.Drive;

/// <summary>Starts and stops resources on a .NET Aspire dashboard, the same way on every OS.</summary>
public static class Aspire
{
    private static readonly TimeSpan PressTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan StateTimeout = TimeSpan.FromSeconds(60);
    private const string RunningState = "Running";
    private const string StoppedState = "Finished|Exited";

    // The resource's row, in either dashboard: the new one (Aspire 17) lists cards, `.resource-row` named by
    // `.resource-row-name`, matched exactly so `web` never finds `web-2`; the older one a grid of `[role=row]`.
    private const string FindRow = """
        const findRow = resource =>
            [...document.querySelectorAll('.resource-row')]
                .find(r => r.querySelector('.resource-row-name')?.textContent.trim() === resource)
            ?? [...document.querySelectorAll('[role=row]')].find(r => r.textContent.includes(resource));
        """;

    // Presses the first label the row has; the dashboard renders rows after the page loads, so the caller polls this
    // until it answers "pressed".
    private const string PressScript = $$"""
        (resource, labels) => {
            {{FindRow}}
            const row = findRow(resource);
            const button = labels.map(l => row?.querySelector(`[aria-label='${l}']`)).find(b => b);
            if (!button) return row ? 'no button' : 'no row';
            button.click();
            return 'pressed';
        }
        """;

    // The new dashboard shows no state word: a running card has a Stop button and a "Started" time, a stopped one a
    // Start button. The older grid names the state in the row, matched by the pattern.
    private const string StateScript = $$"""
        (resource, action, pattern) => {
            {{FindRow}}
            const row = findRow(resource);
            if (!row) return false;
            if (!row.classList.contains('resource-row')) return new RegExp(pattern).test(row.textContent);
            const has = label => !!row.querySelector(`[aria-label='${label}']`);
            return action === 'start'
                ? has(`Stop ${resource}`) && row.textContent.includes('Started')
                : has(`Start ${resource}`);
        }
        """;

    // The row as the dashboard shows it, so a timeout can say what state the resource is stuck in.
    private const string RowScript = $$"""
        (resource) => {
            {{FindRow}}
            const row = findRow(resource);
            if (!row) return '';
            if (row.classList.contains('resource-row')) return row.innerText.split('\n').map(t => t.trim()).filter(t => t).join(' | ');
            return [...row.querySelectorAll('[role=gridcell]')].map(c => c.innerText.trim()).filter(t => t).join(' | ');
        }
        """;

    // Drives the installed Edge or Chrome over the DevTools protocol, so nothing is downloaded.
    public static async Task Run(string action, string resource, string loginUrl)
    {
        var executable = InstalledBrowser.Find(InstalledBrowser.Candidates(), File.Exists);
        await using var browser = await Puppeteer.LaunchAsync(new LaunchOptions
        {
            ExecutablePath = executable,
            Headless = true,
            AcceptInsecureCerts = true,
        });
        await using var page = await browser.NewPageAsync();
        await page.GoToAsync(loginUrl);

        await Press(page, resource, ButtonLabels(action, resource));

        var state = action == "start" ? RunningState : StoppedState;
        try
        {
            await page.WaitForFunctionAsync(StateScript, new WaitForFunctionOptions { Timeout = (int)StateTimeout.TotalMilliseconds }, resource, action, state);
        }
        catch (WaitTaskTimeoutException)
        {
            throw new InvalidOperationException(TimeoutMessage(resource, state, await page.EvaluateFunctionAsync<string>(RowScript, resource)));
        }
        Console.WriteLine($"{resource}: {state}");
    }

    /// <summary>
    /// Names the state the resource is stuck in. A waiting one is held by a resource it depends on; one still running
    /// after a stop has usually relaunched itself into a process the dashboard did not start and cannot stop.
    /// </summary>
    public static string TimeoutMessage(string resource, string state, string row)
    {
        var message = $"{resource} did not reach {state} in {StateTimeout.TotalSeconds:0} s; its dashboard row: {(row.Length > 0 ? row : "(not found)")}";
        if (row.Contains("Waiting", StringComparison.OrdinalIgnoreCase))
        {
            return message + ". A waiting resource starts only once the resources it waits for are up (WaitFor/WaitForStart): " +
                   "check their state";
        }
        if (state == StoppedState && row.Contains(RunningState, StringComparison.OrdinalIgnoreCase))
        {
            return message + ". If the app restarted itself, the dashboard no longer owns that process: quit it from the " +
                   "app, for example its tray menu";
        }
        return message;
    }

    /// <summary>
    /// The Start or Stop button's labels to try: the new dashboard (Aspire 17) names the resource in each button, the
    /// older one says "resource".
    /// </summary>
    public static string[] ButtonLabels(string action, string resource)
    {
        var verb = action == "start" ? "Start" : "Stop";
        return [$"{verb} {resource}", $"{verb} resource"];
    }

    private static async Task Press(IPage page, string resource, string[] labels)
    {
        var deadline = DateTime.UtcNow + PressTimeout;
        var answer = "";
        while (DateTime.UtcNow < deadline)
        {
            answer = await page.EvaluateFunctionAsync<string>(PressScript, resource, labels);
            if (answer == "pressed")
            {
                return;
            }
            await Task.Delay(Cli.Poll);
        }
        throw new InvalidOperationException($"could not press '{labels[0]}' for {resource}: {answer}");
    }
}
