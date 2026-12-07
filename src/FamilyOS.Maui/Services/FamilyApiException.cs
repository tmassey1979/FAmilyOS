using System.Net;

namespace FamilyOS.Maui.Services;

public sealed class FamilyApiException : Exception
{
    public HttpStatusCode StatusCode { get; }

    public FamilyApiException(HttpStatusCode statusCode, string message)
        : base(message) => StatusCode = statusCode;
}
