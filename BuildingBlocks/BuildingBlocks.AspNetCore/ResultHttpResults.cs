using Microsoft.AspNetCore.Http;
using ResulTus;
using ResulTus.AspNetCore;

namespace BuildingBlocks.AspNetCore;

/// <summary>
/// Success shapes for the single-error <c>Result</c>/<c>Result&lt;T&gt;</c> tier composed with the
/// legacy <see cref="ResultStatus.Map"/> selector and <c>ResulTus.AspNetCore</c> problem results.
/// </summary>
public static class ResultHttpResults
{
    /// <summary>Returns 204 on success, or the RFC 9457 problem result.</summary>
    /// <param name="result">The result to project.</param>
    /// <returns>The HTTP result.</returns>
    public static IResult ToNoContentHttpResult(this Result result) =>
        result.ToNoContentHttpResult(ResultStatus.Map);

    /// <summary>Returns 201 Created on success, or the RFC 9457 problem result.</summary>
    /// <typeparam name="T">The success payload type.</typeparam>
    /// <param name="result">The result to project.</param>
    /// <param name="uri">The location of the created resource.</param>
    /// <returns>The HTTP result.</returns>
    public static IResult ToCreatedHttpResult<T>(this Result<T> result, string uri) =>
        result.ToCreatedHttpResult(uri, ResultStatus.Map);

    /// <summary>Returns 202 Accepted on success, or the RFC 9457 problem result.</summary>
    /// <typeparam name="T">The success payload type.</typeparam>
    /// <param name="result">The result to project.</param>
    /// <returns>The HTTP result.</returns>
    public static IResult ToAcceptedHttpResult<T>(this Result<T> result) =>
        result.ToAcceptedHttpResult(ResultStatus.Map);
}
