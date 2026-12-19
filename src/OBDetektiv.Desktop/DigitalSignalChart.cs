using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

public sealed class DigitalSignalChart:Control
{
    public static readonly StyledProperty<DigitalWindow?> ViewProperty=AvaloniaProperty.Register<DigitalSignalChart,DigitalWindow?>(nameof(View));
    public DigitalWindow? View{get=>GetValue(ViewProperty);set=>SetValue(ViewProperty,value);}
    static DigitalSignalChart()=>AffectsRender<DigitalSignalChart>(ViewProperty);
    private static readonly IBrush Active=Brush.Parse("#3289DC");
    private static readonly Pen GridPen=new(Brush.Parse("#536274"),1), MarkerPen=new(Brush.Parse("#CF9231"),1), ActivePen=new(Active,1.5);
    public override void Render(DrawingContext context)
    {
        base.Render(context);var w=View;if(w is null||Bounds.Width<40||Bounds.Height<40)return;
        var plot=new Rect(12,10,Bounds.Width-24,Bounds.Height-20);double X(int t)=>plot.X+(t-w.Start)/(double)(w.End-w.Start)*plot.Width;
        bool pedal=DigitalSignals.Pedal(w.Capture.Step);int lanes=pedal?1:2;double lane=plot.Height/lanes;
        using(context.PushClip(plot))
        {
            for(int i=0;i<=10;i++){double x=plot.X+i*plot.Width/10;context.DrawLine(GridPen,new Point(x,plot.Y),new Point(x,plot.Bottom));}
            for(int i=0;i<lanes;i++)
            {
                double low=plot.Y+i*lane+lane*.78,high=plot.Y+i*lane+lane*.22;
                context.DrawLine(GridPen,new Point(plot.X,low),new Point(plot.Right,low));context.DrawLine(GridPen,new Point(plot.X,high),new Point(plot.Right,high));
                // Points only: do not visually invent a continuous state between samples.
                foreach(var s in w.Capture.Samples)
                {
                    if(s.Milliseconds<w.Start||s.Milliseconds>w.End)continue;
                    bool engine=pedal||i==1;
                    bool? v=engine?s.Engine:s.Column;var x=X(s.Milliseconds);
                    if(v is bool bit){var p=new Point(x,bit?high:low);context.DrawEllipse(Active,ActivePen,p,3,3);}
                    else if(engine?s.EngineReportedUnsupported:s.ColumnReportedUnsupported)
                        context.DrawRectangle(null,MarkerPen,new Rect(x-3,(low+high)/2-3,6,6));
                    else {var y=(low+high)/2;context.DrawLine(MarkerPen,new Point(x-3,y-3),new Point(x+3,y+3));context.DrawLine(MarkerPen,new Point(x-3,y+3),new Point(x+3,y-3));}
                }
            }
            foreach(var s in w.Capture.Samples.Where(s=>s.Marker!="none"&&s.Milliseconds>=w.Start&&s.Milliseconds<=w.End))
            {double x=X(s.Milliseconds);context.DrawLine(MarkerPen,new Point(x,plot.Y),new Point(x,plot.Bottom));}
        }
    }
}
