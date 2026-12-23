using BuildingBlocks.Abstractions.Mediator;
using Microsoft.AspNetCore.Http;
using ResulTus;
using ResulTus.AspNetCore;
using ResulTus.Validation;

namespace BuildingBlocks.AspNetCore;

/// <summary>
/// HTTP projections for the mediator's <see cref="Result{TSuccess,TError}"/> tier.
/// </summary>
/// <remarks>
/// <see cref="Result{TSuccess,TError}"/> carries an application-owned <see cref="RequestError"/>.
/// Every projection delegates to the typed <c>ResulTus.AspNetCore</c> conversions with the
/// <see cref="RequestError"/> projector, validation selector and legacy <see cref="ResultStatus.Map"/>
/// status selector, so validation failures keep rendering the RFC 9457 <c>errors</c> map and legacy
/// codes keep their historical status.
/// </remarks>
public static class RequestResultHttpResults
{
    /// <summary>Returns 200 on success, or the RFC 9457 problem result.</summary>
    /// <typeparam name="T">The success payload type.</typeparam>
    /// <param name="result">The result to project.</param>
    /// <returns>The HTTP result.</returns>
    public static IResult ToHttpResult<T>(this Result<T, RequestError> result) =>
        result.ToHttpResult(
            static requestError => requestError.Error,
            static requestError => requestError.ValidationErrors,
            ResultStatus.Map);

    /// <summary>Returns 204 on success, or the RFC 9457 problem result.</summary>
    /// <typeparam name="T">The success payload type.</typeparam>
    /// <param name="result">The result to project.</param>
    /// <returns>The HTTP result.</returns>
    public static IResult ToNoContentHttpResult<T>(this Result<T, RequestError> result) =>
        result.ToNoContentHttpResult(
            static requestError => requestError.Error,
            static requestError => requestError.ValidationErrors,
            ResultStatus.Map);

    /// <summary>Returns 201 Created on success, or the RFC 9457 problem result.</summary>
    /// <typeparam name="T">The success payload type.</typeparam>
    /// <param name="result">The result to project.</param>
    /// <param name="uri">The location of the created resource.</param>
    /// <returns>The HTTP result.</returns>
    public static IResult ToCreatedHttpResult<T>(this Result<T, RequestError> result, string uri) =>
        result.ToCreatedHttpResult(
            uri,
            static requestError => requestError.Error,
            static requestError => requestError.ValidationErrors,
            ResultStatus.Map);

    /// <summary>Returns 201 Created with a value-driven location on success, or the RFC 9457 problem result.</summary>
    /// <typeparam name="T">The success payload type.</typeparam>
    /// <param name="result">The result to project.</param>
    /// <param name="locationFactory">Builds the location from the created value.</param>
    /// <returns>The HTTP result.</returns>
    public static IResult ToCreatedHttpResult<T>(
        this Result<T, RequestError> result,
        Func<T, string> locationFactory) =>
        result.ToCreatedHttpResult(
            locationFactory,
            static requestError => requestError.Error,
            static requestError => requestError.ValidationErrors,
            ResultStatus.Map);

    /// <summary>Returns 202 Accepted on success, or the RFC 9457 problem result.</summary>
    /// <typeparam name="T">The success payload type.</typeparam>
    /// <param name="result">The result to project.</param>
    /// <returns>The HTTP result.</returns>
    public static IResult ToAcceptedHttpResult<T>(this Result<T, RequestError> result) =>
        result.ToAcceptedHttpResult(
            static requestError => requestError.Error,
            static requestError => requestError.ValidationErrors,
            ResultStatus.Map);

    /// <summary>Maps a request failure to an RFC 9457 problem result.</summary>
    /// <param name="requestError">The request failure.</param>
    /// <returns>The problem result.</returns>
    public static IResult ToProblemHttpResult(this RequestError requestError)
    {
        ArgumentNullException.ThrowIfNull(requestError);

        return requestError.ValidationErrors is { } validationErrors
            ? validationErrors.ToProblemHttpResult()
            : requestError.Error.ToProblemHttpResult();
    }
}
