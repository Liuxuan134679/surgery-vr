using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ShuQi.VR
{
    // 媒体缺失不影响主记录。文件名仅由本轮 GUID、步骤号和事件序号组成。
    internal sealed class ReviewCapture
    {
        internal struct SamplePoint
        {
            public float time;
            public Vector3 left,right,leftTool,rightTool;
            public int mask;
            public Vector3 At(int i)=>i==0?left:i==1?right:i==2?leftTool:rightTool;
        }
        const int FrameBytes=56, MaxFrames=6000;
        readonly List<SamplePoint> pending=new List<SamplePoint>(80);
        string path,step;
        float next;
        HallRigUI rig;
        ProcedureIntake procedure;
        bool unavailable;
        Texture2D image;
        Camera camera;

        public void Close()
        {
            Flush();
            if(image) Object.Destroy(image);
            if(camera) Object.Destroy(camera.gameObject);
        }

        static string DirectoryFor(TrainingRecord r)
        {
            if(!Guid.TryParseExact(r.id,"N",out _)) return null;
            return Path.Combine(HallRecords.SaveDirectory,"Review",r.id);
        }

        public void Sample(TrainingRecord r,bool atVisit)
        {
            if(!rig && next>r.elapsedSeconds) return;
            if(!rig)
            {
                next=r.elapsedSeconds+.1f;
                rig=Object.FindObjectOfType<HallRigUI>();
                procedure=Object.FindObjectOfType<ProcedureIntake>();
            }
            if(!rig || rig.Transitioning || rig.TrackingSuspended || rig.ManualPause || (!atVisit && !procedure)) return;
            var current=atVisit?"S59":procedure.RecordingStep;
            int number=ProcedureCheckpoint.Number(current);
            if(r.stepSeconds?.Length==60 && number>0) r.stepSeconds[number]+=Time.unscaledDeltaTime;
            if(unavailable || next>r.elapsedSeconds) return;
            next=r.elapsedSeconds+.1f;
            if(current!=step)
            {
                Flush();
                step=current;
                path=DirectoryFor(r);
            }
            if(path==null) return;
            var l=rig.player.handLeft;
            var h=rig.player.handRight;
            if(!l || !h || !l.palmTransform || !h.palmTransform) return;
            var p=new SamplePoint { time=r.elapsedSeconds,left=l.palmTransform.position,right=h.palmTransform.position,mask=3 };
            if(l.holdingObj) { p.mask|=4; p.leftTool=l.holdingObj.transform.position; }
            if(h.holdingObj) { p.mask|=8; p.rightTool=h.holdingObj.transform.position; }
            pending.Add(p);
            if(pending.Count>=80) Flush();
        }

        public void Flush()
        {
            if(pending.Count==0) return;
            try
            {
                Directory.CreateDirectory(path);
                using var data=new BinaryWriter(File.Open(Path.Combine(path,step+".bin"),FileMode.Append));
                foreach(var p in pending)
                {
                    if(data.BaseStream.Length>=MaxFrames*FrameBytes) break;
                    data.Write(p.time);
                    data.Write(p.mask);
                    for(int i=0;i<4;i++) { var v=p.At(i); data.Write(v.x);data.Write(v.y);data.Write(v.z); }
                }
            }
            catch(Exception e) { unavailable=true; Debug.LogWarning("本轮轨迹写入失败 "+e.Message); }
            finally { pending.Clear(); }
        }

        internal static List<SamplePoint> Read(TrainingRecord r,string step)
        {
            var points=new List<SamplePoint>();
            var folder=DirectoryFor(r);
            if(folder==null || ProcedureCheckpoint.Number(step)==0) return points;
            try
            {
                var file=Path.Combine(folder,step+".bin");
                if(!File.Exists(file)) return points;
                using var data=new BinaryReader(File.OpenRead(file));
                var length=data.BaseStream.Length;
                if(length>FrameBytes*MaxFrames || length%FrameBytes!=0) return points;
                Vector3 ReadVector()=>new Vector3(data.ReadSingle(),data.ReadSingle(),data.ReadSingle());
                while(data.BaseStream.Position<length)
                {
                    var p=new SamplePoint { time=data.ReadSingle(),mask=data.ReadInt32(),left=ReadVector(),right=ReadVector(),leftTool=ReadVector(),rightTool=ReadVector() };
                    if(!(p.time>=0 && p.time<=r.elapsedSeconds+.1f) || (points.Count>0 && p.time<points[points.Count-1].time) || p.mask<3 || p.mask>15)
                    { points.Clear(); break; }
                    for(int i=0;i<4;i++) if(!(p.At(i).sqrMagnitude<1000000)) { points.Clear(); return points; }
                    points.Add(p);
                }
            }
            catch(Exception) { points.Clear(); }
            return points;
        }

        public void Capture(TrainingRecord r,TrainingEvent e)
        {
            if(!rig || rig.Transitioning || rig.TrackingSuspended || rig.fade.alpha>.12f ||
                e.kind=="流程" || e.kind=="场景" || ProcedureCheckpoint.Number(e.step)==0) return;
            bool problem=e.kind=="错误" || e.kind=="异常" || e.kind=="纠正" || e.kind=="返工";
            int count=0;
            int limit=problem?6:(e.step=="S59" && e.kind=="复查"?3:1);
            for(int i=r.events.Count-1;i>=0;i--)
            {
                var old=r.events[i];
                if(old.step==e.step && !string.IsNullOrEmpty(old.screenshot) && ++count>=limit) return;
            }
            var folder=DirectoryFor(r);
            if(folder==null) return;
            var eye=rig.player.headCamera.transform;
            var previous=RenderTexture.active;
            RenderTexture target=null;
            try
            {
                // 相机随场景销毁，读回纹理在本轮训练结束时释放。
                if(!camera)
                {
                    camera=new GameObject("Review keyframe").AddComponent<Camera>();
                    camera.enabled=false;
                    camera.stereoTargetEye=StereoTargetEyeMask.None;
                    camera.fieldOfView=78;
                    camera.nearClipPlane=.04f;
                    camera.farClipPlane=24;
                }
                camera.transform.SetPositionAndRotation(eye.position,eye.rotation);
                target=RenderTexture.GetTemporary(640,400,24);
                if(!image) image=new Texture2D(640,400,TextureFormat.RGB24,false);
                camera.targetTexture=target;
                camera.Render();
                RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,640,400),0,0);
                Directory.CreateDirectory(folder);
                string file=r.events.Count+".jpg";
                File.WriteAllBytes(Path.Combine(folder,file),image.EncodeToJPG(72));
                e.screenshot=file;
            }
            catch(Exception ex) { Debug.LogWarning("关键帧未保存 "+ex.Message); }
            finally
            {
                RenderTexture.active=previous;
                if(camera) camera.targetTexture=null;
                if(target) RenderTexture.ReleaseTemporary(target);
            }
        }

        internal static Texture2D Photo(TrainingRecord r,int index)
        {
            var folder=DirectoryFor(r);
            if(folder==null || index<0 || index>=r.events.Count || r.events[index].screenshot!=index+".jpg") return null;
            var file=new FileInfo(Path.Combine(folder,index+".jpg"));
            Texture2D result=null;
            try
            {
                if(!file.Exists || file.Length>512000) return null;
                result=new Texture2D(2,2);
                if(result.LoadImage(File.ReadAllBytes(file.FullName),true) && result.width==640 && result.height==400) return result;
            }
            catch(Exception) { }
            if(result) Object.Destroy(result);
            return null;
        }
    }
}
