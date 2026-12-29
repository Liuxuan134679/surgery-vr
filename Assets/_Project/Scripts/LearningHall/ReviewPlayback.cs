using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static ShuQi.VR.ProcedureCheckpoint;

namespace ShuQi.VR
{
    public sealed partial class LearningHallController
    {
        RawImage photo;
        ReviewTrace trace;
        Text stepHeader,eventHeader,eventBody,eventFollow,caption;
        Button prevStep,nextStep,prevEvent,nextEvent,nextError,mediaMode,play,rotate,rewind;
        int eventIndex=-1,photoIndex,followIndex;
        Button follow;
        int[] steps;
        string loadedStep;

        void BuildReplay(Transform panel)
        {
            photo=Box(panel,"Keyframe",-560,121,800,500).gameObject.AddComponent<RawImage>();
            photo.raycastTarget=false;
            trace=Box(panel,"MeasuredPath",-560,132,800,424).gameObject.AddComponent<ReviewTrace>();
            trace.raycastTarget=false;
            trace.clock=Label(panel,"TrajectoryTime",-560,350,810,48,32);
            caption=Label(panel,"MediaNote",-560,-155,860,58,31);
            mediaMode=ActionButton(panel,"MediaMode","查看轨迹",-854,-235,271,SwitchMedia);
            rewind=ActionButton(panel,"Rewind","重播",-605,-235,190,()=>{ trace.Restart(); if(!trace.Playing) trace.Toggle(); });
            play=ActionButton(panel,"PlayTrace","播放",-397,-235,195,trace.Toggle);
            trace.playCaption=play.GetComponentInChildren<Text>();
            rotate=ActionButton(panel,"ChangeView","换视角",-181,-235,203,trace.RotateView);
            stepHeader=Label(panel,"StepHeader",428,325,1090,77,45,"",true);
            stepHeader.color=LightBlue;
            eventHeader=Label(panel,"EventHeader",428,242,1090,68,39,"",true);
            eventBody=Label(panel,"EventBody",428,127,1090,164,37,"",true);
            eventBody.resizeTextForBestFit=true;
            eventBody.resizeTextMinSize=27;
            eventBody.resizeTextMaxSize=37;
            eventFollow=Label(panel,"Subsequent",300,-22,840,119,33,"",true);
            eventFollow.color=LightBlue;
            follow=ActionButton(panel,"GoFollow","去查看",856,-22,240,()=>SelectEvent(followIndex));
            prevStep=ActionButton(panel,"EarlierStep","上一步",42,-130,305,()=>MoveStep(-1));
            nextStep=ActionButton(panel,"LaterStep","下一步",370,-130,305,()=>MoveStep(1));
            nextError=ActionButton(panel,"NextProblem","下一处问题",762,-130,430,JumpError);
            nextError.image.color=Selected;
            prevEvent=ActionButton(panel,"EarlierEvent","上一事件",202,-235,487,()=>SelectEvent(eventIndex-1));
            nextEvent=ActionButton(panel,"LaterEvent","下一事件",733,-235,487,()=>SelectEvent(eventIndex+1));
        }

        static bool Problem(TrainingEvent e)=>e.kind=="错误" || e.kind=="异常" || e.kind=="返工";
        void OpenReplay(TrainingRecord r)
        {
            steps=r.events.Select(e=>Number(e.step)).Where(n=>n!=0).Distinct().OrderBy(n=>n).ToArray();
            nextError.interactable=r.events.Any(e=>Problem(e) && Number(e.step)>0);
            if(eventIndex<0) MoveTo(steps[0]);
            else SelectEvent(eventIndex);
        }
        void MoveTo(int step)
        {
            var events=SelectedRecord.events;
            var code=Code(step);
            int index=events.FindIndex(e=>e.step==code && e.kind!="场景" && e.kind!="流程");
            SelectEvent(index<0?events.FindIndex(e=>e.step==code):index);
        }
        void MoveStep(int delta)
        {
            int next=Array.IndexOf(steps,Number(SelectedRecord.events[eventIndex].step))+delta;
            if(next>=0 && next<steps.Length) MoveTo(steps[next]);
        }
        void JumpError()
        {
            var events=SelectedRecord.events;
            for(int i=1;i<=events.Count;i++)
            {
                int index=(eventIndex+i)%events.Count;
                if(Problem(events[index]) && Number(events[index].step)>0) { SelectEvent(index); return; }
            }
        }
        static string Short(string message,int limit)=>message.Length<=limit?message:message.Substring(0,limit-1)+"…";
        void SelectEvent(int index)
        {
            var r=SelectedRecord;
            var events=r.events;
            if(index<0 || index>=events.Count || Number(events[index].step)==0) return;
            eventIndex=index;
            var e=events[index];
            int n=Number(e.step);
            int stepIndex=Array.IndexOf(steps,n);
            prevStep.interactable=stepIndex>0;
            nextStep.interactable=stepIndex<steps.Length-1;
            prevEvent.interactable=index>0 && Number(events[index-1].step)>0;
            nextEvent.interactable=index+1<events.Count && Number(events[index+1].step)>0;
            stepHeader.text=e.step+"    "+TrainingSummary.Categories[TrainingSummary.Category(n)]+"     ·     "+(stepIndex+1)+" / "+steps.Length+" 步";
            eventHeader.text=e.seconds.ToString("F1")+" 秒     [ "+e.kind+" ]     事件 "+(index+1)+" / "+events.Count;
            eventHeader.color=Problem(e)?GoldText:Color.white;
            eventBody.text=Short(e.message,128);
            followIndex=events.FindIndex(index+1,x=>x.step==e.step && (x.kind=="纠正" || x.kind=="求助" || x.kind=="完成" || x.kind=="结束"));
            follow.interactable=followIndex>=0;
            eventFollow.text=followIndex<0?"本步骤无后续纠正、求助或完成记录。":
                "同一步后续    "+events[followIndex].seconds.ToString("F1")+" 秒  "+events[followIndex].kind+"\n"+Short(events[followIndex].message,23);
            if(photo.texture) Destroy(photo.texture);
            photo.texture=null;
            photoIndex=index;
            if(string.IsNullOrEmpty(e.screenshot))
            {
                int prior=events.FindLastIndex(index,x=>x.step==e.step && !string.IsNullOrEmpty(x.screenshot));
                photoIndex=prior>=0?prior:events.FindIndex(x=>x.step==e.step && !string.IsNullOrEmpty(x.screenshot));
            }
            photo.texture=ReviewCapture.Photo(r,photoIndex);
            if(loadedStep!=e.step)
            {
                loadedStep=e.step;
                trace.Load(ReviewCapture.Read(r,e.step),e.seconds);
            }
            else trace.Seek(e.seconds);
            DisplayMedia(!photo.texture && trace.Count>0);
        }
        void SwitchMedia()=>DisplayMedia(!trace.gameObject.activeSelf);
        void DisplayMedia(bool motion)
        {
            trace.gameObject.SetActive(motion);
            trace.clock.gameObject.SetActive(motion);
            photo.gameObject.SetActive(!motion && photo.texture);
            mediaMode.GetComponentInChildren<Text>().text=motion?"查看画面":"查看轨迹";
            mediaMode.interactable=motion || trace.Count>0;
            rewind.gameObject.SetActive(motion);
            play.gameObject.SetActive(motion);
            rotate.gameObject.SetActive(motion);
            rewind.interactable=play.interactable=trace.Count>1;
            trace.playCaption.text="播放";
            if(motion)
            {
                caption.text="青  左手    蓝  右手    黄 / 橙  左 / 右手器械";
                if(!trace.Playing && trace.Count>1) trace.Toggle();
            }
            else
            {
                caption.text=photo.texture?(photoIndex==eventIndex?"事件画面":"同一步关键帧")+"    "+SelectedRecord.events[photoIndex].seconds.ToString("F1")+" 秒":"本事件无可用关键帧";
                if(trace.Count==0) caption.text+="    /    无轨迹";
            }
        }

        void ClearMedia()
        {
            if(photo && photo.texture) { Destroy(photo.texture); photo.texture=null; }
            loadedStep=null;
            if(trace) trace.Load(null,0);
        }
        void OnDestroy()=>ClearMedia();
    }
}
