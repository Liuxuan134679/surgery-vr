using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Point=ShuQi.VR.ReviewCapture.SamplePoint;

namespace ShuQi.VR
{
    // 仅绘制本地实测点。按原时间间距播放，不移动场景中的手或器械。
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ReviewTrace : Graphic
    {
        static readonly Color[] Ink={new Color32(71,222,201,255),new Color32(118,174,255,255),
            new Color32(255,201,96,255),new Color32(255,151,97,255)};
        List<Point> points;
        public Text clock,playCaption;
        public bool Playing { get; private set; }
        public bool SideView { get; private set; }
        public int Count=>points?.Count??0;
        int frame,shownFrame=-1;
        bool shownSide,shownPlaying;
        float time,scale;
        Vector2 origin;

        internal void Load(List<Point> samples,float selected)
        {
            points=samples;
            Seek(selected);
        }
        public void Seek(float selected)
        {
            frame=0;
            shownFrame=-1;
            Playing=false;
            SideView=false;
            if(Count>0)
            {
                time=Mathf.Max(points[0].time,selected-2f);
                while(frame<Count-1 && points[frame+1].time<=time) frame++;
                if(frame==Count-1) Restart();
                Fit();
            }
            SetVerticesDirty();
        }
        public void Toggle()
        {
            if(frame==Count-1) Restart();
            Playing=!Playing;
        }
        public void Restart()
        {
            if(Count==0) return;
            time=points[0].time;
            frame=0;
            SetVerticesDirty();
        }
        public void RotateView() { SideView=!SideView; Fit(); }
        Vector2 Project(Vector3 v)=>new Vector2(v.x,SideView?v.y:v.z);
        void Fit()
        {
            if(Count==0) return;
            var min=Project(points[0].left);
            var max=min;
            foreach(var p in points)
                for(int j=0;j<4;j++)
                    if((p.mask & (1<<j))!=0)
                    {
                        var v=Project(p.At(j));
                        min=Vector2.Min(min,v);
                        max=Vector2.Max(max,v);
                    }
            origin=(max+min)*.5f;
            var rect=rectTransform.rect;
            scale=Mathf.Min((rect.width-55)/Mathf.Max(.2f,max.x-min.x),(rect.height-55)/Mathf.Max(.2f,max.y-min.y));
            SetVerticesDirty();
        }
        void Update()
        {
            if(!Playing || Count<2 || HallRigUI.GameplayPaused) return;
            time+=Time.unscaledDeltaTime;
            if(frame==Count-1) { Playing=false; return; }
            if(points[frame+1].time-points[frame].time>1f) time=points[frame+1].time;
            if(time<points[frame+1].time) return;
            while(frame<Count-1 && points[frame+1].time<=time) frame++;
            SetVerticesDirty();
        }

        static void Line(VertexHelper mesh,Vector2 a,Vector2 b,float width,Color c)
        {
            var n=Vector2.Perpendicular(b-a).normalized*width;
            int start=mesh.currentVertCount;
            mesh.AddVert(a-n,c,Vector2.zero);
            mesh.AddVert(a+n,c,Vector2.zero);
            mesh.AddVert(b+n,c,Vector2.zero);
            mesh.AddVert(b-n,c,Vector2.zero);
            mesh.AddTriangle(start,start+1,start+2); mesh.AddTriangle(start,start+2,start+3);
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if(Count==0) return;
            Color grid=new Color32(39,67,83,255);
            for(int x=-380;x<=380;x+=76) Line(mesh,new Vector2(x,-190),new Vector2(x,190),1,grid);
            for(int y=-190;y<=190;y+=76) Line(mesh,new Vector2(-380,y),new Vector2(380,y),1,grid);
            int start=Mathf.Max(0,frame-38);
            for(int j=0;j<4;j++)
            {
                for(int i=start;i<=frame;i++)
                {
                    var p=points[i];
                    if((p.mask & (1<<j))==0) continue;
                    Vector2 b=(Project(p.At(j))-origin)*scale;
                    if(i>start && (points[i-1].mask & (1<<j))!=0 && p.time-points[i-1].time<.6f &&
                        Vector3.Distance(p.At(j),points[i-1].At(j))<.5f)
                    {
                        Vector2 a=(Project(points[i-1].At(j))-origin)*scale;
                        var ink=Ink[j]; ink.a=1f-(frame-i)/44f;
                        Line(mesh,a,b,3,ink);
                    }
                    if(i==frame)
                    {
                        int size=j<2?13:10;
                        Line(mesh,b-Vector2.right*size,b+Vector2.right*size,size,Ink[j]);
                    }
                }
            }
        }
        void LateUpdate()
        {
            if(Count==0 || !clock || (shownFrame==frame && shownSide==SideView && shownPlaying==Playing)) return;
            shownFrame=frame;
            shownSide=SideView;
            shownPlaying=Playing;
            playCaption.text=Playing?"暂停":"播放";
            string value=(SideView?"正视":"俯视")+"   "+points[frame].time.ToString("F1")+" / "+points[Count-1].time.ToString("F1")+" 秒";
            if(clock.text!=value) clock.text=value;
        }
    }
}
