using UnityEngine;
using static ShuQi.VR.PreparationBench;

namespace ShuQi.VR
{
    public sealed partial class PreopCheck
    {
        Transform patch,cut,ties,exposed,guide,guard;
        public Transform Specimen { get; private set; }
        public string SpecimenId { get; private set; }
        public bool Detached { get; private set; }
        public Vector3 ProtectedPoint=>guard.position;
        public bool InDish=>inDish;
        bool carrying,inDish,specimenLost,wrongArea;
        int TargetCount=>CurrentStage==Stage.S28?5:CurrentStage==Stage.S32?3:
            CurrentStage==Stage.S31 || CurrentStage==Stage.S35?2:1;

        void CreatePatch()
        {
            patch=Instantiate(intake.excisionStages,operationSiteRoot,false).transform;
            cut=patch.Find("Incision");
            for(int i=0;i<cut.childCount;i++) cut.GetChild(i).gameObject.SetActive(false);
            cut.gameObject.SetActive(true);
            exposed=patch.Find("Exposed");
            ties=exposed.Find("Attachments");
            exposed.gameObject.SetActive(false);
            Specimen=patch.Find("Specimen");
            var sessionId=intake.Preview?System.Guid.NewGuid().ToString("N"):intake.Session.Record.SpecimenOwner;
            Specimen.name=SpecimenId="SP-"+sessionId;
            Specimen.gameObject.SetActive(false);
            guide=Disc(patch,"Contact",operationSiteRoot.position,.020f,Gold);
            guide.GetComponent<MeshFilter>().sharedMesh=intake.contactRing;
            guard=Disc(patch,"Protected",SitePoint(.048f,0,.003f),.021f,Red);
        }

        void Expose()
        {
            // 仅关闭原占位外观，保留 S09 有效笔迹和照明所依赖的参考坐标。
            lesionDome.GetComponent<Renderer>().enabled=false;
            inkTrail.enabled=false;
            cut.gameObject.SetActive(false);
            exposed.gameObject.SetActive(true);
            Specimen.gameObject.SetActive(true);
        }

        public Vector3 ContactPoint
        {
            get
            {
                switch(CurrentStage)
                {
                    case Stage.S28:return SitePoint(0,TemplateZ[Mathf.Min(Contacts,4)],.004f);
                    case Stage.S30:return SitePoint(-.023f,0,.006f);
                    case Stage.S31:return Contacts==0?Specimen.position+patch.up*.009f:patch.TransformPoint(.026f,.02f,0);
                    case Stage.S32:return ties.GetChild(Mathf.Min(Contacts,2)).position+patch.up*.004f;
                    case Stage.S33:return ties.GetChild(3).position+patch.up*.004f;
                    case Stage.S34:return carrying?ExchangePoint:Specimen.position+patch.up*.009f;
                    case Stage.S35:return Contacts==0?Specimen.position+Vector3.up*.01f:patch.TransformPoint(0,.02f,0);
                    default:return AssessmentPoint;
                }
            }
        }

        void MarkContact(bool show)
        {
            guide.gameObject.SetActive(show && Case.guides);
            if(!show) return;
            guide.rotation=CurrentStage==Stage.S35 && Contacts==0?Quaternion.identity:patch.rotation;
            guide.position=ContactPoint+guide.up*.003f;
        }

        bool HeldAt(Vector3 p,float tolerance)
        {
            if(Vector3.Distance(p,ContactPoint)>tolerance) { holdContact=0; return false; }
            holdContact+=Time.deltaTime;
            return holdContact>=.075f;
        }

        void UpdateTissue()
        {
            var hand=Holding(ActiveTool);
            if(hand!=squeezingHand) { squeezingHand=hand; pinchArmed=false; holdContact=0; }
            if(carrying) { TransferSample(hand); return; }
            if(!hand || Contacts>=TargetCount) return;
            bool knife=CurrentStage==Stage.S28;
            Vector3 tip=knife?EdgeTip:ForcepsTip;
            Vector3 p=patch.InverseTransformPoint(tip);
            bool atSkin=Mathf.Abs(p.z)<.068f && Mathf.Abs(p.x)<.066f;
            if(atSkin && (p.y<-.006f || Vector3.Distance(tip,ProtectedPoint)<.013f))
            {
                BlockOperation("X07 接触保护区，示教坐标 "+p.ToString("F3"));
                return;
            }
            if(knife && (Vector3.Dot(-Blade.transform.right,patch.up)>-.18f || Mathf.Abs(p.z-TemplateZ[Contacts])>.0054f))
            { holdContact=0; return; }
            if(CurrentStage==Stage.S34)
            {
                if(hand.GetSqueezeAxis()<.22f) pinchArmed=true;
                if(!pinchArmed || hand.GetSqueezeAxis()<.68f) return;
                pinchArmed=false;
                if(!Detached || Vector3.Distance(tip,ContactPoint)>.019f)
                { intake.Notice("松开扳机，先将张开的镊尖对准标本。",true); return; }
                if(!intake.Record(StepId,"夹取同一标本 "+SpecimenId)) return;
                carrying=true;
                Specimen.SetParent(Forceps.transform,true);
                Specimen.position=tip;
                PulseHaptic(hand.left);
                ShowExcision();
                return;
            }
            bool incorrect=CurrentStage==Stage.S31 && atSkin && p.y<.022f && Mathf.Abs(p.z)>.038f;
            bool tooEarly=(CurrentStage==Stage.S32 || CurrentStage==Stage.S33) &&
                Vector3.Distance(tip,Specimen.position)<.013f && hand.GetSqueezeAxis()>.7f;
            if(incorrect || tooEarly)
            {
                if(!wrongArea && intake.Record(StepId,incorrect?"误指背景组织":"尚有附着，禁止提前提取","错误"))
                    intake.Notice(incorrect?"这里是周围组织，请重新观察。":"连接未清零，不能提取。",true);
                wrongArea=true;
                holdContact=0;
                return;
            }
            wrongArea=false;
            float reach=knife?.010f:CurrentStage==Stage.S35?.021f:.014f;
            if(!HeldAt(tip,reach)) return;
            if(!intake.Record(StepId,"接触 "+(Contacts+1)+"/"+TargetCount+" "+p.ToString("F3"),"示教点")) return;
            if(knife)
            {
                cut.GetChild(Contacts).gameObject.SetActive(true);
                if(Contacts==TargetCount-1) inkTrail.enabled=false;
            }
            if(CurrentStage==Stage.S32) ties.GetChild(Contacts).gameObject.SetActive(false);
            if(CurrentStage==Stage.S33) { ties.GetChild(3).gameObject.SetActive(false); Detached=true; }
            PulseHaptic(hand.left);
            Contacts++;
            holdContact=0;
            ShowExcision();
        }

        void TransferSample(Autohand.Hand hand)
        {
            if(hand && hand.GetSqueezeAxis()>.28f)
            { Specimen.position=ForcepsTip; return; }
            if(hand && InExchange(ForcepsTip))
            {
                if(!intake.Record(StepId,"松开放入 E 盘 "+SpecimenId,"交接")) return;
                Specimen.SetParent(handoffTray,true);
                Specimen.position=ExchangePoint+Vector3.up*.009f;
                exchangeMark.gameObject.SetActive(false);
                carrying=false;
                inDish=true;
                Contacts=1;
                ShowExcision();
                return;
            }
            LoseSpecimen();
            BlockOperation("X06 标本在交接盘外松开，护士协助找回 "+SpecimenId);
        }

        void LoseSpecimen()
        {
            carrying=false;
            specimenLost=true;
            Specimen.SetParent(patch,true);
            Specimen.gameObject.SetActive(false);
        }

        void RecoverSpecimen()
        {
            specimenLost=false;
            Specimen.SetParent(fieldStand,true);
            Specimen.position=FieldTray+new Vector3(0,.027f,.13f);
            Specimen.gameObject.SetActive(true);
        }

        string TissueResult()
        {
            switch(CurrentStage)
            {
                case Stage.S28:return "五个刃口接触点已确认，刀具停放 "+PairId;
                case Stage.S30:return "切换显露模型，在体标本 "+SpecimenId;
                case Stage.S31:return "已指认肿物及边界";
                case Stage.S32:return "周边三处连接已解除";
                case Stage.S33:return "剩余连接清零，确认游离 "+SpecimenId;
                case Stage.S34:return "标本入盘 "+SpecimenId;
                default:return "标本与创腔已分别检查，病理待回报 "+SpecimenId;
            }
        }

        void ShowTissue()
        {
            bool done=Contacts==TargetCount;
            MarkContact(!done && !carrying);
            string name,action;
            switch(CurrentStage)
            {
                case Stage.S28:name="切开示教"; action="握柄，让刀尖沿紫线依次轻触五点。"; break;
                case Stage.S30:name="辅助显露"; action="用床旁镊尖接触切口一侧的显露点。"; break;
                case Stage.S31:name="区分组织"; action=Contacts==0?"用镊尖指认黄色肿物。":"再指认右侧边缘。"; break;
                case Stage.S32:name="周边分离示教"; action="镊尖依次轻触三处连接，勿提前提拉。"; break;
                case Stage.S33:name="检查剩余附着"; action="用镊尖接触最后一处连接。"; break;
                case Stage.S34:name="标本转移"; action=carrying?"保持扳机，在右侧蓝色标本盘内松开。":"张开镊尖，对准标本后扣扳机夹取。"; break;
                default:name="双区复查"; action=Contacts==0?"用镊尖指认盘中标本。":"用镊尖指认创腔基底。"; break;
            }
            intake.Content(name+"    "+Contacts+" / "+TargetCount,
                done?"已完成接触，请将器械放回床旁台。\n"+TissueResult().Split(' ')[0]:action+"\n单手示教，红色区域禁止接触。",
                done?"放稳后确认本步。":Case.guides?"金色标记为下一接触点。":"教学标记已关闭，请按模型指认。","确认本步");
        }
    }
}
