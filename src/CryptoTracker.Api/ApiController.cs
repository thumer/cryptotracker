using Microsoft.AspNetCore.Mvc;

namespace CryptoTracker.Api;

/// <summary>
/// Base of every controller. Actions return <see cref="TypedResults"/>: every answer is written by
/// the framework's result types, like the answers of filters and of the /api fallback.
/// </summary>
[ApiController]
public abstract class ApiController : ControllerBase;
