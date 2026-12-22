using OBDetektiv.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace OBDetektiv.Desktop;

// The dialog owns an immutable text snapshot. No reading of the source file after preview.
public sealed class CsvImportDialog : Window
{
    private readonly string _csv;
    private readonly ComboBox _separator=new(){ItemsSource=new[]{"Semikolon (;) ","Komma (,)","Tabulator"},SelectedIndex=0};
    private readonly ComboBox _decimal=new(){ItemsSource=new[]{"Punkt (.)","Komma (,)"},SelectedIndex=-1};
    private readonly ComboBox _format=new(){ItemsSource=new[]{"Relative Sekunden","ISO-Zeitstempel mit Offset"},SelectedIndex=-1};
    private readonly TextBox _start=new(){PlaceholderText="2026-01-01T10:00:00+01:00",MaxLength=64};
    private readonly ComboBox _time=new();
    private readonly StackPanel _mapping=new(){Spacing=6};
    private readonly TextBlock _preview=new(){TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _status=new(){TextWrapping=TextWrapping.Wrap};
    private readonly Button _validate=new(){Content="Vollständig prüfen",IsEnabled=false};
    private readonly Button _accept=new(){Content="Messwerte übernehmen",IsEnabled=false};
    private readonly Button _save=new(){Content="Zuordnung speichern",IsEnabled=false};
    private readonly Button _headers=new(){Content="Spalten anzeigen"};
    private readonly Button _auto=new(){Content="Automatisch zuordnen"};
    private readonly TextBlock _autoNotes=new(){TextWrapping=TextWrapping.Wrap};
    private CsvSuggestion? _suggestion;
    private readonly List<(ObdMode01.Pid Pid,ComboBox Header,ComboBox Unit)> _columns=[];
    private IReadOnlyList<string> _header=[];
    private TelemetryRecording? _validated;
    private CsvMapping? _validatedMapping;
    private bool _busy;
    private bool _closed;
    public CsvImportDialog(string csv)
    {
        _csv=csv;Title="OBDetektiv · CSV-Importassistent";Width=780;Height=740;MinWidth=560;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var body=new StackPanel{Spacing=10,Margin=new Thickness(20)};
        body.Children.Add(new TextBlock{Text="Externe Messwertaufnahme",FontSize=22,FontWeight=FontWeight.SemiBold});
        body.Children.Add(new TextBlock{Text="Spalten und Einheiten bewusst zuordnen. Die Datei bleibt unverändert; die Datenquelle bleibt extern und unbestätigt.",TextWrapping=TextWrapping.Wrap});
        body.Children.Add(new TextBlock{Text="Messprotokolle anderer Apps werden an den Spaltennamen erkannt und vorgeschlagen. Bitte den Vorschlag ansehen, Einheiten prüfen und erst dann übernehmen.",TextWrapping=TextWrapping.Wrap});
        body.Children.Add(_auto);body.Children.Add(_autoNotes);
        body.Children.Add(Label("1 · Trennzeichen",_separator));body.Children.Add(_headers);body.Children.Add(_preview);
        body.Children.Add(Label("2 · Dezimaltrennzeichen",_decimal));body.Children.Add(Label("Zeitformat",_format));body.Children.Add(Label("Startzeit mit Offset (nur relative Sekunden)",_start));body.Children.Add(Label("Zeitspalte",_time));
        body.Children.Add(new TextBlock{Text="3 · Messgrößen (nicht benötigte Spalten frei lassen)",FontWeight=FontWeight.SemiBold});body.Children.Add(_mapping);
        body.Children.Add(new TextBlock{Text="Bei Saugrohrdruck ausschließlich bestätigte Absolutdruckwerte auswählen. Nicht aus relativen Ladedruckwerten ableiten.",TextWrapping=TextWrapping.Wrap});
        body.Children.Add(_validate);body.Children.Add(_status);body.Children.Add(_save);body.Children.Add(_accept);
        var cancel=new Button{Content="Abbrechen"};body.Children.Add(cancel);Content=new ScrollViewer{Content=body};
        _separator.SelectionChanged+=(_,_)=>{_header=[];_mapping.Children.Clear();_columns.Clear();_time.ItemsSource=null;_preview.Text="Trennzeichen geändert. Spalten neu anzeigen.";Invalidate();};
        _decimal.SelectionChanged+=(_,_)=>Invalidate();_format.SelectionChanged+=(_,_)=>Invalidate();_time.SelectionChanged+=(_,_)=>Invalidate();_start.TextChanged+=(_,_)=>Invalidate();
        _headers.Click+=(_,_)=>LoadHeaders();_auto.Click+=(_,_)=>ApplySuggestion();
        Opened+=(_,_)=>ApplySuggestion();_validate.Click+=async(_,_)=>await ValidateAll();
        _accept.Click+=(_,_)=>{if(!_busy&&_validated is {} r)Close(r);};cancel.Click+=(_,_)=>Close(null);
        _save.Click+=async(_,_)=>await SaveMapping();Closed+=(_,_)=>_closed=true;
    }
    private static StackPanel Label(string label,Control input)=>new(){Spacing=3,Children={new TextBlock{Text=label},input}};
    private string Separator=>_separator.SelectedIndex switch{0=>";",1=>",",2=>"\t",_=>throw new InvalidDataException("Trennzeichen auswählen.")};
    private void Invalidate()
    {
        _validated=null;_validatedMapping=null;_accept.IsEnabled=false;_save.IsEnabled=false;_validate.IsEnabled=!_busy&&_header.Count>0;
        _status.Text="Zuordnung vollständig prüfen, bevor sie übernommen wird.";
    }
    private void LoadHeaders()
    {
        if(_busy)return;_header=[];_columns.Clear();_mapping.Children.Clear();_time.ItemsSource=null;Invalidate();
        try
        {
            var preview=ExternalMeasurements.Preview(_csv,Separator);_header=preview.Headers;
            static string Clip(string value)=>value.Length<=60?value:value[..60]+"…";
            _preview.Text=$"{_header.Count} Spalten · erste {preview.Rows.Count} Datenzeilen (max. 8 Spalten sichtbar)\n"+string.Join(" | ",_header.Take(8).Select(Clip))+"\n"+string.Join("\n",preview.Rows.Select(r=>string.Join(" | ",r.Take(8).Select(Clip))));
            _time.ItemsSource=_header;_time.SelectedIndex=-1;
            foreach(var p in ObdMode01.Pids.Concat(ObdMode01.Extra))
            {
                // Index 0 is an explicit unused choice; header names need not be unique with the placeholder.
                var header=new ComboBox{ItemsSource=new[]{"— nicht importieren —"}.Concat(_header).ToArray(),SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
                var unit=new ComboBox{ItemsSource=ExternalMeasurements.Units(p.Key),SelectedIndex=-1,HorizontalAlignment=HorizontalAlignment.Stretch};
                var line=new Grid{ColumnDefinitions=new ColumnDefinitions("180,*,150"),ColumnSpacing=8};
                var title=new TextBlock{Text=p.Label,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};line.Children.Add(title);Grid.SetColumn(header,1);line.Children.Add(header);Grid.SetColumn(unit,2);line.Children.Add(unit);
                _mapping.Children.Add(line);_columns.Add((p,header,unit));header.SelectionChanged+=(_,_)=>Invalidate();unit.SelectionChanged+=(_,_)=>Invalidate();
            }
            Invalidate();
        }catch(Exception ex){_header=[];_status.Text="Vorschau fehlgeschlagen: "+ex.Message;_preview.Text="";_validate.IsEnabled=false;}
    }
    // Fills the form from the automatic proposal. Nothing is imported; the person still checks and confirms.
    private void ApplySuggestion()
    {
        if(_busy)return;
        try{_suggestion=CsvAutoMapping.Suggest(_csv);}
        catch(Exception ex){_suggestion=null;_autoNotes.Text="Keine automatische Zuordnung möglich: "+ex.Message;return;}
        var sg=_suggestion;
        _separator.SelectedIndex=sg.Separator switch{";"=>0,","=>1,_=>2};
        LoadHeaders();if(_header.Count==0)return;
        _decimal.SelectedIndex=sg.DecimalSeparator switch{"."=>0,","=>1,_=>-1};
        _format.SelectedIndex=sg.TimeFormat switch{"elapsed-seconds"=>0,"iso-offset"=>1,_=>-1};
        _time.SelectedIndex=sg.TimeHeader is {} t?_header.ToList().IndexOf(t):-1;
        foreach(var c in _columns)
        {
            var hit=sg.Columns.FirstOrDefault(x=>x.Metric==c.Pid.Key);
            c.Header.SelectedIndex=hit is null?0:_header.ToList().IndexOf(hit.Header)+1;
            c.Unit.SelectedItem=hit?.Unit;
        }
        _autoNotes.Text=sg.Columns.Count==0?"Keine Spalte erkannt. Bitte selbst zuordnen."
            :$"Vorschlag: {sg.Columns.Count} Messgrößen erkannt ({string.Join(", ",sg.Columns.Select(c=>c.Label+(c.UnitAssumed?" (Einheit angenommen)":"")))})."+
             (sg.Unmatched.Count>0?$"\nNicht zugeordnet: {string.Join(", ",sg.Unmatched.Take(12))}{(sg.Unmatched.Count>12?" …":"")}":"")+
             (sg.Notes.Count>0?"\n"+string.Join("\n",sg.Notes):"");
        Invalidate();
    }
    private CsvMapping CreateMapping()
    {
        if(_time.SelectedIndex<0||_format.SelectedIndex<0||_decimal.SelectedIndex<0)throw new InvalidDataException("Zeitspalte, Zeitformat und Dezimaltrennzeichen auswählen.");
        var columns=new List<CsvColumn>();foreach(var c in _columns){if(c.Header.SelectedIndex<=0)continue;var unit=c.Unit.SelectedItem as string??throw new InvalidDataException("Einheit für "+c.Pid.Label+" auswählen.");columns.Add(new(_header[c.Header.SelectedIndex-1],c.Pid.Key,unit));}
        var relative=_format.SelectedIndex==0;
        var m=new CsvMapping("autodiag.csv-mapping.v1",Separator,_decimal.SelectedIndex==0?".":",",_header[_time.SelectedIndex],relative?"elapsed-seconds":"iso-offset",relative?ExternalMeasurements.ExplicitStart(_start.Text??""):null,columns);ExternalMeasurements.Validate(m);return m;
    }
    private void SetBusy(bool busy)
    {
        _busy=busy;_separator.IsEnabled=_headers.IsEnabled=_decimal.IsEnabled=_format.IsEnabled=_start.IsEnabled=_time.IsEnabled=_mapping.IsEnabled=!busy;
        _validate.IsEnabled=!busy&&_header.Count>0;_accept.IsEnabled=_save.IsEnabled=!busy&&_validated is not null;
    }
    private async Task ValidateAll()
    {
        if(_busy)return;Invalidate();SetBusy(true);_status.Text="Gesamte Datei wird geprüft…";
        try
        {
            var m=CreateMapping();var r=await Task.Run(()=>ExternalMeasurements.Parse(_csv,m));if(_closed)return;
            MeasurementWorkbench.ValidateRecording(r);_validated=r;_validatedMapping=m;
            _status.Text=$"Geprüft: {r.Frames.Count} Messrahmen · {r.Frames[0].CapturedAt:O} bis {r.Frames[^1].CapturedAt:O}\n"+
                string.Join("\n",m.Columns.Select(c=>$"{c.Metric}: {r.Frames.Count(f=>f.Values.Any(v=>v.Id==c.Metric&&v.Value is not null))}/{r.Frames.Count} Werte verfügbar"))+"\nExterne Quelle, keine bestätigte ECU-Identität.";
        }catch(Exception ex){if(!_closed)_status.Text="Import nicht möglich: "+ex.Message;}
        finally{if(!_closed)SetBusy(false);}
    }
    private async Task SaveMapping()
    {
        if(_busy||_validatedMapping is not {} m)return;SetBusy(true);
        try{var file=await StorageProvider.SaveFilePickerAsync(new(){Title="JSON-Zuordnung speichern",SuggestedFileName="OBDetektiv-csv-mapping.json",DefaultExtension="json",ShowOverwritePrompt=true});if(file is null||_closed)return;var path=file.TryGetLocalPath()??throw new InvalidOperationException("Lokale Datei erforderlich.");using var s=new FileStream(path,FileMode.CreateNew,FileAccess.Write);using var writer=new StreamWriter(s);await writer.WriteAsync(ReportJson.Serialize(m));_status.Text+="\nZuordnung lokal gespeichert (enthält Spaltennamen und ggf. Startzeit).";}
        catch(Exception ex){if(!_closed)_status.Text+="\nZuordnung nicht gespeichert: "+ex.Message;}finally{if(!_closed)SetBusy(false);}
    }
}
