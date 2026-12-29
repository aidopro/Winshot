namespace Winshot;
using SD=System.Drawing;
using G=System.Drawing.Drawing2D;

internal sealed partial class SceneRaster {
    void DrawPointer(double time){
        int i=PointerTrack.Before(track.Clicks,time);
        var accent=Ink(style.Accent);
        double since=i<0?999:time-track.Clicks[i].Time;
        float basis=Max(8,Min(w,h)/32f)*(float)style.Size;
        if(style.Click>0&&since<=.58){
            var eventPos=track.Clicks[i];var center=ContentPoint(eventPos.X,eventPos.Y);
            double unit=since/.58;int opacity=(int)(240*(1-unit*unit));
            float radius=basis*(style.Click==1?(float)(.15+unit*1.12):style.Click==2?1.4f:.58f);
            if(style.Click==2){
                using var shade=new SD.SolidBrush(SD.Color.FromArgb(opacity/2,0,0,0));
                using var ring=new G.GraphicsPath(G.FillMode.Alternate);ring.AddRectangle(box);
                ring.AddEllipse(center.X-radius,center.Y-radius,radius*2,radius*2);g.FillPath(shade,ring);
            }
            using var line=new SD.Pen(SD.Color.FromArgb(opacity,accent),Max(1,basis*.09f));
            g.DrawEllipse(line,center.X-radius,center.Y-radius,radius*2,radius*2);
        }
        var current=track.Position(time,style.Smooth*.01);
        if(current==null||style.Idle&&time-current.Time>style.Delay)return;
        int key=PointerTrack.Before(track.Activity,time);
        if(style.Typing&&key>=0&&track.Activity[key].Event==3&&time-track.Activity[key].Time<.65)return;
        float press=style.Bounce&&since<=.24?1-.25f*(float)Sin(since*PI/.24):1;
        float angle=0;
        if(style.Sway>0&&track.Position(time-.065,style.Smooth*.01) is PointerDot old)
            angle=(float)Clamp((current.X-old.X)*style.Sway*3,-28,28);
        void Cursor(PointerDot p,int opacity){
            var loc=ContentPoint(p.X,p.Y);var save=g.Save();
            g.TranslateTransform(loc.X,loc.Y);g.RotateTransform(angle);
            float k=basis*press/30;g.ScaleTransform(k,k);
            using var light=new SD.SolidBrush(SD.Color.FromArgb(opacity,style.Shape==0?SD.Color.White:accent));
            using var outline=new SD.Pen(SD.Color.FromArgb(opacity,style.Shape==0?SD.Color.FromArgb(14,19,31):SD.Color.White),2.2f){LineJoin=G.LineJoin.Round};
            if(style.Shape==0){
                SD.PointF[] poly=[new(0,0),new(2,25),new(8,19),new(14,30),new(19,27),new(13,17),new(22,16)];
                g.FillPolygon(light,poly);g.DrawPolygon(outline,poly);
            }else if(style.Shape==1){g.FillEllipse(light,-8,-8,16,16);g.DrawEllipse(outline,-8,-8,16,16);}
            else{using var stroke=new SD.Pen(light,3);g.DrawEllipse(outline,-12,-12,24,24);g.DrawEllipse(stroke,-10,-10,20,20);}
            g.Restore(save);
        }
        if(style.Trail>0)for(int j=4;j>0;j--){
            var ghost=track.Position(time-.00027*style.Trail*j,style.Smooth*.01);
            if(ghost!=null)Cursor(ghost,(5-j)*14);
        }
        Cursor(current,255);
    }
}
