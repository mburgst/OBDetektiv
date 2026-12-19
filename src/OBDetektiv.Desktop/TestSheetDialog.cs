using OBDetektiv.Core;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace OBDetektiv.Desktop;

internal static class TestSheetDialog
{
    public static async Task<string> Save(Control view,string name,Func<string> render)
    {
        if(TopLevel.GetTopLevel(view) is not {} top)return "Kein Dateidialog verfügbar.";
        try
        {
            var file=await top.StorageProvider.SaveFilePickerAsync(new()
            {
                Title="Privates Prüfblatt als neue Datei speichern",
                SuggestedFileName=$"OBDetektiv-{name}.html",DefaultExtension="html",
                FileTypeChoices=[new FilePickerFileType("HTML"){Patterns=["*.html"]}]
            });
            if(file==null)return "";
            var path=file.TryGetLocalPath()??throw new InvalidOperationException("Lokale HTML-Datei erforderlich.");
            await Task.Run(()=>OfflineEvidenceFiles.SaveHtml(path,render()));
            return "Privates Prüfblatt gespeichert · unverschlüsselte HTML-Datei.";
        }
        catch(Exception ex){return "Nicht gespeichert · "+ex.Message;}
    }
}
