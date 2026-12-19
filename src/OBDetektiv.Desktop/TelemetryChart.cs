using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using OBDetektiv.Core;
namespace OBDetektiv.Desktop;
public sealed class TelemetryChart:Control
{
    public static readonly StyledProperty<IReadOnlyList<TelemetryFrame>?> FramesProperty=AvaloniaProperty.Register<TelemetryChart,IReadOnlyList<TelemetryFrame>?>(nameof(Frames));
    public static readonly StyledProperty<string> MetricProperty=AvaloniaProperty.Register<TelemetryChart,string>(nameof(Metric),"coolant");
    public IReadOnlyList<TelemetryFrame>? Frames{get=>GetValue(FramesProperty);set=>SetValue(FramesProperty,value);}
    public string Metric{get=>GetValue(MetricProperty);set=>SetValue(MetricProperty,value);}
    static TelemetryChart()=>AffectsRender<TelemetryChart>(FramesProperty,MetricProperty);
    private static readonly IBrush SignalBrush=Brush.Parse("#3289DC");
    private static readonly Pen GridPen=new(Brush.Parse("#536274"),1), SignalPen=new(SignalBrush,2.5);
    public override void Render(DrawingContext context)
    {
        base.Render(context);if(Bounds.Width<=24||Bounds.Height<=24)return;
        var plot=new Rect(12,12,Bounds.Width-24,Bounds.Height-24);
        for(int i=0;i<=4;i++){var y=plot.Y+i*plot.Height/4;context.DrawLine(GridPen,new Point(plot.X,y),new Point(plot.Right,y));}
        var frames=Frames;if(frames is null||frames.Count==0)return;
        var metric=Metric;double? Value(TelemetryFrame f){foreach(var v in f.Values)if(v.Id==metric)return v.Value;return null;}
        double min=double.PositiveInfinity,max=double.NegativeInfinity;
        foreach(var f in frames)if(Value(f) is double v&&double.IsFinite(v)){min=Math.Min(min,v);max=Math.Max(max,v);}
        if(!double.IsFinite(min)||!double.IsFinite(max))return;
        if(max-min<0.00001){min-=0.5;max+=0.5;}
        double span=Math.Max(1,(frames[^1].CapturedAt-frames[0].CapturedAt).TotalSeconds);Point? prior=null;
        foreach(var f in frames){if(Value(f) is not double v||!double.IsFinite(v)){prior=null;continue;}var p=new Point(plot.X+(f.CapturedAt-frames[0].CapturedAt).TotalSeconds/span*plot.Width,plot.Bottom-(v-min)/(max-min)*plot.Height);if(prior is Point last)context.DrawLine(SignalPen,last,p);else context.DrawEllipse(SignalBrush,null,p,3,3);prior=p;}
    }
}
