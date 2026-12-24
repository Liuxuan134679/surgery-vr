using UnityEngine;
using UnityEngine.UI;

namespace ShuQi.VR
{
    // A schematic body map for the case card. Coordinates are relative to the diagram rect.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class BackDiagram : Graphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r=rectTransform.rect;
            void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color tint)
            {
                int start=mesh.currentVertCount;
                foreach(var p in new[]{a,b,c,d}) mesh.AddVert(new Vector3(r.center.x+p.x*r.width,r.center.y+p.y*r.height,0),tint,Vector2.zero);
                mesh.AddTriangle(start,start+1,start+2);
                mesh.AddTriangle(start+2,start+3,start);
            }
            void Oval(float x,float y,float w,float h,Color tint)
            {
                var center=new Vector2(x,y);
                var last=center+new Vector2(w,0);
                for(int i=1;i<=36;i++)
                {
                    float a=i*Mathf.PI/18;
                    var next=center+new Vector2(w*Mathf.Cos(a),h*Mathf.Sin(a));
                    Quad(center,last,next,center,tint);
                    last=next;
                }
            }
            var skin=new Color(.46f,.74f,.77f);
            void Band(float y,float radius,float below,float end)
                => Quad(new Vector2(-radius,y),new Vector2(radius,y),new Vector2(end,below),new Vector2(-end,below),skin);
            Oval(0,.323f,.131f,.153f,skin);
            Band(.23f,.085f,.115f,.095f);
            Band(.115f,.095f,.048f,.31f);
            Band(.048f,.31f,-.19f,.215f);
            Band(-.19f,.215f,-.42f,.185f);
            foreach(int side in new[]{-1,1})
                Quad(new Vector2(.228f*side,.025f),new Vector2(.31f*side,.048f),new Vector2(.426f*side,-.39f),new Vector2(.33f*side,-.39f),skin);
            var mark=new Color(1f,.63f,.28f);
            Oval(.063f,-.032f,.088f,.08f,new Color(.06f,.28f,.31f));
            Oval(.063f,-.032f,.055f,.05f,mark);
        }
    }
}
