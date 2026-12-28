using System;
using System.Linq;
using UnityEngine;

namespace ShuQi.VR
{
    // 只在首次真正到达批次起点时保存。恢复时由同一套生成函数重建运行时对象。
    [Serializable]
    public sealed class ProcedureCheckpoint
    {
        internal static readonly int[] Starts={0,5,7,13,19,27,39,48,60};
        internal static readonly string[] Titles={"","病历与身份","术前核查","备物与清点","术区与局麻","切除与标本","关闭与清点","术后与复诊"};
        public int version=1,batch,pack;
        public string owner,patient,birth,product,firstGauze,firstAudit,finalAudit;
        public string bandName,bandBirth,statedProcedure,statedSite;
        public bool assessed;
        public bool[] risks,assisted;
        public Vector3[] ink;
        public Vector3 patientPosition;
        public Quaternion patientRotation,lamp;
        public float height;
        public string[] items,retiredIds,retiredNames,needles;
        public int[] revisions;
        public bool deep,rinse;
        internal string First=>Code(Starts[batch]);
        internal string Last=>Code(Starts[batch+1]-1);
        internal string Range=>First+"–"+Last;
        internal static string Code(int n)=>"S"+n.ToString("00");
        internal static int Number(string step)
        {
            if(step==null || step.Length!=3 || step[0]!='S' || step[1]<'0' || step[1]>'5' || step[2]<'0' || step[2]>'9') return 0;
            int n=(step[1]-'0')*10+step[2]-'0';
            return n>=5?n:0;
        }

        internal static ProcedureCheckpoint Find(TrainingRecord r,int batch)
        {
            if(r==null || r.practiceBatch!=0 || batch<1 || batch>7 || r.checkpoints==null) return null;
            var p=r.checkpoints.Find(x=>x!=null && x.batch==batch);
            if(p==null || p.version!=1 || p.owner!=r.id || p.risks==null || string.IsNullOrEmpty(p.patient) ||
               string.IsNullOrEmpty(p.birth) || !r.events.Exists(e=>e.step==p.First)) return null;
            bool Done(string step,string text="")=>r.events.Exists(e=>e.step==step && e.kind=="完成" && e.message.Contains(text));
            if(batch>=2 && !Done(Code(Starts[batch]-1))) return null;
            if(batch>=3 && (p.ink==null || p.ink.Length<5 || p.pack<1 || !Done("S12") || Mathf.Abs(p.height)>.1f)) return null;
            if(batch>=4 && (p.items?.Length!=9 || p.revisions?.Length!=9 || p.items.Distinct().Count()!=9 ||
               p.items.Any(string.IsNullOrWhiteSpace) || p.retiredIds==null || p.retiredIds.Length!=p.retiredNames?.Length ||
               !Done("S17") || !Done("S18"))) return null;
            if(batch>=5 && !Done("S26")) return null;
            if(batch>=6 && (!Done("S36","SP-"+r.id) || !Done("S38") || string.IsNullOrEmpty(p.firstGauze))) return null;
            if(batch>=7 && (string.IsNullOrEmpty(p.firstAudit) || string.IsNullOrEmpty(p.finalAudit) ||
               !Done("S39",p.firstAudit) || !Done("S47",p.finalAudit) || p.needles==null ||
               p.needles.Length<(p.deep?4:3) || p.needles.Length!=p.assisted?.Length)) return null;
            return p;
        }
    }

    public sealed partial class PreopCheck
    {
        internal void Checkpoint(int batch)
        {
            if(intake.Preview || intake.Session.StartPoint!=null) return;
            var record=intake.Session.Record;
            if(record.checkpoints.Exists(x=>x.batch==batch)) return;
            var p=new ProcedureCheckpoint { batch=batch,owner=record.id,patient=intake.patientName,birth=intake.birthDate,
                risks=cards.Select(c=>c.abnormal).ToArray(),deep=intake.closure.deepLayer,rinse=Case.rinse };
            if(batch==1)
            {
                p.assessed=intake.assessmentComplete;
                p.bandName=intake.bandName;
                p.bandBirth=intake.bandBirthDate;
                p.statedProcedure=intake.statedProcedure;
                p.statedSite=intake.statedSite;
            }
            if(batch>=3)
            {
                p.ink=new Vector3[inkTrail.positionCount];
                inkTrail.GetPositions(p.ink);
                p.pack=PackSerial;
                p.height=bedHeightOffset;
                p.patientPosition=patientReferenceRoot.position;
                p.patientRotation=patientReferenceRoot.rotation;
                p.lamp=lightHeadPivot.rotation;
            }
            if(batch>=4)
            {
                p.product=suppliedProduct;
                p.items=ledger.Select(x=>x.id).ToArray();
                p.revisions=ledger.Select(x=>x.revision).ToArray();
                p.retiredIds=retired.Select(x=>x.id).ToArray();
                p.retiredNames=retired.Select(x=>x.name).ToArray();
            }
            if(batch>=6) { p.firstGauze=firstGauzeId; p.rinse=rinsed; }
            if(batch==7)
            {
                p.firstAudit=firstSnapshot; p.finalAudit=finalSnapshot; p.deep=deepRequired;
                p.needles=needles.Select(n=>n.id).ToArray();
                p.assisted=needles.Select(n=>n.assisted).ToArray();
            }
            record.checkpoints.Add(p);
            if(!HallRecords.SaveSessions()) intake.Notice("阶段起点暂未写入，将在下次保存时重试。",true);
        }
    }
}
