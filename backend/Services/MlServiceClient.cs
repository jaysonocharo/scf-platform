using System.Net.Http.Headers;
using System.Net.Http.Json;
using ScfPlatform.Api.DTOs;

namespace ScfPlatform.Api.Services;

// Forwards the uploaded PDF to FastAPI (POST /api/v1/etims/extract)
public class MlServiceClient(HttpClient httpClient)
{
    public async Task<EtimsExtractResponse> ExtractEtimsAsync(
        IFormFile pdfFile,
        CancellationToken cancellationToken = default)
    {
        using var form = new MultipartFormDataContent();
        await using var stream = pdfFile.OpenReadStream();
        using var fileContent = new StreamContent(stream);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");

        form.Add(fileContent, "file", pdfFile.FileName);

        using var response = await httpClient.PostAsync(
            "/api/v1/etims/extract",
            form,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException(
                $"eTIMS extraction failed ({(int)response.StatusCode}): {body}");
        }

        var result = await response.Content.ReadFromJsonAsync<EtimsExtractResponse>(
            cancellationToken: cancellationToken);

        return result ?? throw new InvalidOperationException("ML service returned an empty response.");
    }
}