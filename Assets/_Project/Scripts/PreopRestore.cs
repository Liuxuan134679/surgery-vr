using System;
using System.Linq;
using Autohand;
using UnityEngine;
using static ShuQi.VR.PreparationBench;

namespace ShuQi.VR
{
    public sealed partial class PreopCheck
    {
        // 仅在新载入的操作室、遮罩尚未撤掉时执行。前序核查只读原病例，不复制事件。
        internal void Restore(ProcedureCheckpoint p)
        {
            if(p!=ProcedureCheckpoint.Find(intake.Session.Source,p.batch) || p.risks.Length!=cards.Length)
                throw new InvalidOperationException("病例版本或问询项已变化");
            intake.patientName=p.patient;
            intake.birthDate=p.birth;
            ApplyX01TeamCorrection(0);
            intake.closure.deepLayer=p.deep;
            Case.rinse=p.rinse;
            for(int i=0;i<cards.Length;i++) cards[i].abnormal=p.risks[i];
            if(p.batch>=3) RestorePreparation(p);
            if(p.batch>=4) RestoreLedger(p);
            if(p.batch>=5) RestoreField();
            if(p.batch>=6) RestoreExcision(p);
            if(p.batch==7) RestoreClosure(p);
            var stand=p.batch==3?preparationStand:p.batch==5 || p.batch==6?countBench.stand:intake.bedsideStand;
            PanelPose(stand,out var center,out var rotation);
            intake.rig.player.SetPosition(stand.position,stand.rotation);
            intake.panel.transform.SetPositionAndRotation(center,rotation);
            if(bedsideBoard) bedsideBoard.gameObject.SetActive(stand==intake.bedsideStand);
            if(preparationGuideBoard) preparationGuideBoard.gameObject.SetActive(false);
            switch(p.batch)
            {
                case 2: Begin(); break;
                case 3: CurrentStage=Stage.S13; ShowPreparation(); break;
                case 4: BeginField(); break;
                case 5: ShowExcision(); break;
                case 6: ShowClosure(); break;
                case 7: CurrentStage=Stage.S48; StartAftercare(); ShowPost(); break;
            }
            if(CurrentStage.ToString()!=p.First) throw new InvalidOperationException("阶段入口不可用");
        }

        void RestorePreparation(ProcedureCheckpoint p)
        {
            foreach(var card in cards)
            {
                card.asked=card.answered=card.recorded=true;
                card.reviewed=card.abnormal;
            }
            ApplyX01TeamCorrection(1);
            ApplyX01TeamCorrection(2);
            inkTrail.positionCount=p.ink.Length;
            inkTrail.SetPositions(p.ink);
            siteRegionConfirmed=Completed=true;
            PackSerial=p.pack;
            surgicalBed.position+=Vector3.up*p.height;
            bedHeightOffset=p.height;
            if(bedFootprint) bedFootprint.position=new Vector3(bedFootprint.position.x,.06f,bedFootprint.position.z);
            patientReferenceRoot.SetPositionAndRotation(p.patientPosition,p.patientRotation);
            void Position(Grabbable item,Transform home,Vector3 scale,PlacePoint socket)
            {
                UnlockSupply(item,home,scale);
                socket.Place(item);
                if(socket.placedObject!=item) throw new InvalidOperationException("支撑未就位 "+item.name);
                item.GetComponent<Collider>().enabled=false;
            }
            Position(headSupport,headSupportHome,StowedHeadScale,headSupportSocket);
            Position(limbSupport,limbSupportHome,StowedLimbScale,limbSupportSocket);
            Position(foldedPrivacyCover,coverHome,StowedCoverScale,privacyCoverSocket);
            headSupport.transform.localScale=PlacedHeadScale;
            limbSupport.transform.localScale=PlacedLimbScale;
            foldedPrivacyCover.GetComponent<Renderer>().enabled=false;
            lowerBodyCoverExpanded.SetActive(true);
            headSupportPlaced=limbSupportPlaced=privacyCoverPlaced=comfortConfirmed=postureAdjusted=PositioningCompleted=true;
            lightHeadPivot.rotation=p.lamp;
            lightPowerOn=bedHeightAdjusted=leftReachConfirmed=rightReachConfirmed=zoneRuleConfirmed=WorkspaceCompleted=true;
            lightHandle.isGrabbable=false;
            SnapLightHandleToSocket();
            Physics.SyncTransforms();
            UpdateLightBeamVisuals();
            for(int i=0;i<SignInItemCount;i++)
            {
                var error=GetSignInPrereqError(i,out _);
                if(error!=null) throw new InvalidOperationException(error);
                signInConfirmed[i]=true;
            }
            // 同正常 S12 交付路径，EnsureSignInRig 在其余阶段会重置备物台。
            CurrentStage=Stage.S12;
            SignInCompleted=PreparationAreaUnlocked=true;
            ActivateSinglePrepPack();
            SetupPreparation();
        }

        void RestoreLedger(ProcedureCheckpoint p)
        {
            preparedSupplyPack.SetActive(false);
            PackTurned=CapOn=MaskOn=GlovesReady=CountConfirmed=ProductAccepted=true;
            SetGloveStation(prepBench);
            gloveArea.gameObject.SetActive(false);
            for(int i=0;i<2;i++)
            {
                gloved[i]=true;
                ColorHand(i,new Color(.16f,.72f,1f));
            }
            countBench=new PreparationBench(instrumentCartRoot,intake,prepMaterial);
            SetUpCount();
            for(int i=0;i<ledger.Length;i++)
            {
                var row=ledger[i];
                if(i>0) Offer(row);
                row.item.name=row.id=p.items[i];
                row.revision=p.revisions[i];
                row.placed=true;
                Put(row.item,row.target,Quaternion.identity,true);
                row.item.GetComponent<BoxCollider>().enabled=false;
                Tint(row.tile,Mint);
                Counted++;
            }
            pending=null;
            for(int i=0;i<p.retiredIds.Length;i++) retired.Add((p.retiredIds[i],p.retiredNames[i],Isolated));
            suppliedProduct=p.product;
            if(!S19Ready) throw new InvalidOperationException("准备区或用品复核失败");
        }

        void RestoreField()
        {
            SetupFieldStand();
            Forceps.gameObject.SetActive(false);
            ExpandDrape();
            var go=Instantiate(ledger[8].source.gameObject,fieldStand);
            go.SetActive(false);
            Syringe=PreparationBench.Grab(go,new Vector3(.026f,.085f,.026f));
            Syringe.name=ledger[8].id;
            handoffTray=handoffTableRoot.Find("SM_OPR_Tray_01");
            DrapePlaced=LabelVerified=SyringeDisposed=EffectConfirmed=TouchTested=askedPatient=TimeOutConfirmed=true;
            verifiedLabel=LabelCode;
            readMask=31;
            if(!ReadyToConfirm) throw new InvalidOperationException("术区复核失败");
            gloveBoundary=Disc(fieldStand,"OuterContact",FieldTray+new Vector3(0,.006f,-.11f),.135f,Red,"外围区");
            CurrentStage=Stage.S27;
            SetupPairStation();
        }

        void RestoreExcision(ProcedureCheckpoint p)
        {
            BladeSocket.Place(Blade);
            Handle.gameObject.SetActive(false);
            atCart=false;
            pairChecked=HandedOver=true;
            handoffTray.position=trayHome;
            exchangeMark.gameObject.SetActive(false);
            CreatePatch();
            Expose();
            ties.gameObject.SetActive(false);
            Detached=true;
            PackSpecimen();
            SentForReview=true;
            firstGauze=NewPart(6,FieldTray,Vector3.one*.04f);
            firstGauze.name=firstGauzeId=p.firstGauze;
            gauze=NewPart(6,FieldTray,Vector3.one*.04f);
            StartAssessment();
            if(irrigator) irrigator.gameObject.SetActive(false);
            rinsed=p.rinse;
            cavityChecked=true;
            ActiveTool=null;
            CurrentStage=Stage.S39;
            StartAudit();
            if(!MatchesSpecimen || !PairValid) throw new InvalidOperationException("标本或刀具不一致");
            if(p.batch==6 && SimulatedFault==CountFault.None && AuditProblem()!=null)
                throw new InvalidOperationException(AuditProblem());
        }

        void RestoreClosure(ProcedureCheckpoint p)
        {
            deepDone=deepRequired=p.deep;
            countedBefore=finalCounted=routeChosen=true;
            firstSnapshot=p.firstAudit;
            finalSnapshot=p.finalAudit;
            SetupClosureTools();
            for(int i=0;i<p.needles.Length;i++)
            {
                CreateNeedle(p.needles[i]);
                ReturnNeedle(p.assisted[i]);
            }
            for(int i=deepRequired?-1:0;i<3;i++)
            {
                StitchIndex=i;
                TieOff();
                Working.valid=true;
            }
            deep.knot.gameObject.SetActive(false);
            deep.thread.enabled=false;
            tail.gameObject.SetActive(false);
            inspected=7;
            DisplayEdges();
            slotHint.SetActive(false);
            MoveSharpsBox(sharpsHome);
            handoffTray.gameObject.SetActive(trayWasActive);
            CurrentStage=Stage.S47;
            StartAudit();
            if(AuditProblem()!=null || string.Join("、",audit.Select(r=>r.id+"="+r.place))!=finalSnapshot)
                throw new InvalidOperationException(AuditProblem() ?? "最终清点条目不一致");
        }
    }
}
