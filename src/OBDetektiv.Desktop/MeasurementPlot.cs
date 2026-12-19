using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using OBDetektiv.Core;
namespace OBDetektiv.Desktop;

public record MeasurementPlotData(IReadOnlyList<TelemetryFrame> Frames,MeasurementReview Review,MeasurementTrack Track);
public sealed class MeasurementPlot:Control
{
    public static readonly StyledProperty<MeasurementPlotData?> DataProperty=AvaloniaProperty.Register<MeasurementPlot,MeasurementPlotData?>(nameof(Data));
    public MeasurementPlotData? Data{get=>GetValue(DataProperty);set=>SetValue(DataProperty,value);}
    static MeasurementPlot()=>AffectsRender<MeasurementPlot>(DataProperty);
    private static readonly IBrush SampleBrush=Brush.Parse("#3289DC");
    private static readonly Pen GridPen=new(Brush.Parse("#778899"),1), APen=new(Brush.Parse("#A46CCB"),2), BPen=new(Brush.Parse("#24A98A"),2), EventPen=new(Brush.Parse("#D28D25"),1), RefPen=new(Brush.Parse("#D28D25"),2);
    public override void Render(DrawingContext context)
    {
        base.Render(context);var d=Data;if(d is null||Bounds.Width<40||Bounds.Height<40)return;
        var r=d.Review;var t=d.Track;var plot=new Rect(12,10,Bounds.Width-24,Bounds.Height-20);
        double span=(r.End-r.Start).TotalSeconds;
        double X(int i)=>plot.X+(span>0?(d.Frames[i].CapturedAt-r.Start).TotalSeconds/span:(i-r.First)/(double)Math.Max(1,r.Last-r.First))*plot.Width;
        double lo=t.Statistics.Minimum??t.ManualReference??0,hi=t.Statistics.Maximum??t.ManualReference??1;
        if(t.ManualReference is double target){lo=Math.Min(lo,target);hi=Math.Max(hi,target);}
        if(hi-lo<0.00001){lo-=0.5;hi+=0.5;}
        double Y(double v)=>plot.Bottom-(v-lo)/(hi-lo)*plot.Height;
        using(context.PushClip(plot))
        {
            for(int i=0;i<=4;i++){var y=plot.Y+i*plot.Height/4;context.DrawLine(GridPen,new Point(plot.X,y),new Point(plot.Right,y));var x=plot.X+i*plot.Width/4;context.DrawLine(GridPen,new Point(x,plot.Y),new Point(x,plot.Bottom));}
            if(t.ManualReference is double reference)context.DrawLine(RefPen,new Point(plot.X,Y(reference)),new Point(plot.Right,Y(reference)));
            for(int i=r.First;i<=r.Last;i++)
            {
                var v=d.Frames[i].Values.Single(m=>m.Id==t.Id).Value;var x=X(i);
                if(v is double value)context.DrawEllipse(SampleBrush,null,new Point(x,Y(value)),2,2);
                else {var y=plot.Bottom-4;context.DrawLine(EventPen,new Point(x-2,y-2),new Point(x+2,y+2));context.DrawLine(EventPen,new Point(x-2,y+2),new Point(x+2,y-2));}
            }
            foreach(var m in r.Markers)if(m.Frame>=r.First&&m.Frame<=r.Last)context.DrawLine(EventPen,new Point(X(m.Frame),plot.Y),new Point(X(m.Frame),plot.Bottom));
            context.DrawLine(APen,new Point(X(t.A.Frame),plot.Y),new Point(X(t.A.Frame),plot.Bottom));
            context.DrawLine(BPen,new Point(X(t.B.Frame),plot.Y),new Point(X(t.B.Frame),plot.Bottom));
        }
    }
}
