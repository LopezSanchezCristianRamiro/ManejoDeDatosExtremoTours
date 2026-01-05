using Google.Apis.Auth.OAuth2;
using Google.Apis.Drive.v3;
using Google.Apis.Services;
using Google.Apis.Util.Store;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

public static class GoogleDriveOAuthHelper
{
    public static async Task<DriveService> BuildServiceAsync(
        string clientSecretJsonPath,
        string appName = "ExtremoTours-Docs",
        string tokenFolderName = "ExtremoTours.GoogleTokens")
    {
        using var stream = new FileStream(clientSecretJsonPath, FileMode.Open, FileAccess.Read);
        var credPath = Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData),
            tokenFolderName);

        var credential = await GoogleWebAuthorizationBroker.AuthorizeAsync(
            GoogleClientSecrets.FromStream(stream).Secrets,
            new[] { DriveService.ScopeConstants.DriveFile }, // acceso a archivos creados por la app
            "user",
            CancellationToken.None,
            new FileDataStore(credPath, true)
        );

        return new DriveService(new BaseClientService.Initializer
        {
            HttpClientInitializer = credential,
            ApplicationName = appName
        });
    }
}
