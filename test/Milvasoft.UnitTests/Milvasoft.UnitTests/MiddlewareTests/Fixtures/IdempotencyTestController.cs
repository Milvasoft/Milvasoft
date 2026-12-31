using Microsoft.AspNetCore.Mvc;
using Milvasoft.Middlewares.Idempotency;

namespace Milvasoft.UnitTests.MiddlewareTests.Fixtures;

/// <summary>
/// Behavior of the actions of <see cref="IdempotencyTestController"/>.
/// </summary>
public sealed class IdempotencyTestAction
{
    private int _callCount;

    public int CallCount => _callCount;

    /// <summary>
    /// Gets the number of the call and returns the result of the action.
    /// </summary>
    public Func<ControllerBase, int, Task<IActionResult>> Handler { get; set; } = (controller, call) => Task.FromResult<IActionResult>(controller.Ok(new { call }));

    public Task<IActionResult> RunAsync(ControllerBase controller) => Handler(controller, Interlocked.Increment(ref _callCount));
}

[Route("orders")]
public class IdempotencyTestController(IdempotencyTestAction action) : ControllerBase
{
    private readonly IdempotencyTestAction _action = action;

    [HttpPost]
    [MilvaIdempotent]
    public Task<IActionResult> Create() => _action.RunAsync(this);

    [HttpPut]
    [MilvaIdempotent]
    public Task<IActionResult> Replace() => _action.RunAsync(this);

    [HttpPost("{id}/pay")]
    [MilvaIdempotent]
    public Task<IActionResult> Pay(int id) => _action.RunAsync(this);

    [HttpPost("required")]
    [MilvaIdempotent(Required = true)]
    public Task<IActionResult> CreateRequired() => _action.RunAsync(this);
}
