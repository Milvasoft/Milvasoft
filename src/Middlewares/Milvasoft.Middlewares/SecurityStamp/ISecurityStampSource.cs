namespace Milvasoft.Middlewares.SecurityStamp;

/// <summary>
/// Reads the current security stamp of a user from the data store of the application. The application implements it.
/// </summary>
public interface ISecurityStampSource
{
    /// <summary>
    /// Returns the current stamp of the user, the value the application puts in the tokens it creates.
    /// </summary>
    /// <remarks>
    /// Read it from the primary database without change tracking: the method is called again when the stamp changes while it is read, and a
    /// tracked entity would return the old value. Throw when the value cannot be read, do not return null then.
    /// </remarks>
    /// <param name="userId">Id of the user, the text of the user id claim.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The stamp. Null when the user does not exist or must not have access, all tokens of the user are rejected then.</returns>
    Task<string> GetSecurityStampAsync(string userId, CancellationToken cancellationToken = default);
}
