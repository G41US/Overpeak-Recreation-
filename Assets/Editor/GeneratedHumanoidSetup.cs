using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace OverPeak.EditorTools
{
    public static class GeneratedHumanoidSetup
    {
        private const string Root="Assets/Resources/RealWorld";
        [MenuItem("OverPeak/Prepare Generated Humanoids")]
        public static void Prepare()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach(string role in new[]{"Hero","Hero0","Hero1","Hero2","Hero3","Enemy","Civilian0","Civilian1","Civilian2"})
            {
                string path=Root+"/Generated/"+role+"/"+role+".fbx";
                if(!File.Exists(path))continue;
                Configure(path,role);
            }
            PrepareLicensedHero();
            AssetDatabase.SaveAssets();
        }
        private static void PrepareLicensedHero()
        {
            const string path="Assets/ExternalHero/Superman.fbx";
            if(!File.Exists(path))return;
            var importer=AssetImporter.GetAtPath(path) as ModelImporter;
            if(importer==null)throw new Exception("External Superman FBX import missing");
            importer.animationType=ModelImporterAnimationType.Human;importer.avatarSetup=ModelImporterAvatarSetup.CreateFromThisModel;importer.importAnimation=true;importer.SaveAndReimport();
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(model==null)throw new Exception("External Superman model import failed");
            var instance=UnityEngine.Object.Instantiate(model);
            try{
                var animator=instance.GetComponentInChildren<Animator>();
                if(animator==null||animator.avatar==null||!animator.avatar.isValid||!animator.avatar.isHuman||instance.GetComponentInChildren<SkinnedMeshRenderer>()==null)throw new Exception("External Superman must have a valid Unity Humanoid rig and skinned mesh");
                var controller=AssetDatabase.LoadAssetAtPath<AnimatorController>(Root+"/Hero0.controller");if(controller==null)throw new Exception("Missing retargetable Hero0 controller");
                animator.runtimeAnimatorController=controller;animator.applyRootMotion=false;
                PrefabUtility.SaveAsPrefabAsset(instance,Root+"/LicensedSuperman.prefab");
            }finally{UnityEngine.Object.DestroyImmediate(instance);}
        }
        private static void Configure(string path,string role)
        {
            var importer=AssetImporter.GetAtPath(path) as ModelImporter;
            if(importer==null)throw new Exception("FBX importer missing: "+path);
            importer.animationType=ModelImporterAnimationType.Human;
            importer.avatarSetup=ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation=true;
            importer.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation=ModelImporterMaterialLocation.InPrefab;
            importer.materialName=ModelImporterMaterialName.BasedOnMaterialName;
            importer.SaveAndReimport();
            Debug.Log("Animation import (humanoid) "+role+": "+importer.defaultClipAnimations.Length+" takes.");
            if(importer.defaultClipAnimations.Length==0)
            {
                importer.animationType=ModelImporterAnimationType.Generic;
                importer.SaveAndReimport();
                Debug.Log("Animation import (generic) "+role+": "+importer.defaultClipAnimations.Length+" takes.");
            }
            var takes=importer.defaultClipAnimations;
            if(takes.Length>0){foreach(var take in takes){string n=take.name.ToLowerInvariant();take.loopTime=n.Contains("idle")||n.Contains("walk")||n.Contains("run")||n.Contains("skydive");take.lockRootRotation=true;take.lockRootHeightY=true;take.lockRootPositionXZ=true;}importer.clipAnimations=takes;importer.SaveAndReimport();}
            var clips=AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c=>!c.name.StartsWith("__preview__")).ToArray();
            if(clips.Length==0)throw new Exception("No imported animation clips after Blender FBX conversion: "+path);
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if(model==null)throw new Exception("Model import failed: "+path);
            var obj=UnityEngine.Object.Instantiate(model);
            try
            {
                ExplicitCharacterMaterials.Apply(obj,path,role);
                var animator=obj.GetComponentInChildren<Animator>();
                if(animator==null||animator.avatar==null||!animator.avatar.isValid)
                    throw new Exception("Invalid animation avatar: "+path);
                string controllerPath=Root+"/"+role+".controller";
                var controller=AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
                if(controller!=null){AssetDatabase.DeleteAsset(controllerPath);controller=null;}
                if(controller==null)
                {
                    controller=AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
                    controller.AddParameter("Speed",AnimatorControllerParameterType.Float);
                    controller.AddParameter("Flying",AnimatorControllerParameterType.Bool);
                    controller.AddParameter("Hovering",AnimatorControllerParameterType.Bool);
                    controller.AddParameter("Grounded",AnimatorControllerParameterType.Bool);
                    controller.AddParameter("Attacking",AnimatorControllerParameterType.Bool);
                    var sm=controller.layers[0].stateMachine;
                    var idle=Find(clips,"idle")??clips[0];
                    var walk=Find(clips,"walk")??idle;
                    var run=Find(clips,"run")??walk;
                    var blend=new BlendTree{name="Locomotion",blendType=BlendTreeType.Simple1D,blendParameter="Speed",useAutomaticThresholds=false};
                    AssetDatabase.AddObjectToAsset(blend,controller);
                    blend.AddChild(idle,0);blend.AddChild(walk,.7f);blend.AddChild(run,1.5f);
                    var state=sm.AddState("Locomotion");state.motion=blend;sm.defaultState=state;
                    AddState(sm,state,"Hover",idle,"Hovering");
                    AddState(sm,state,"Airborne",Find(clips,"skydive")??Find(clips,"jump"),"Flying");
                    AddState(sm,state,"Attack",clips.FirstOrDefault(c=>c.name.IndexOf("combo",StringComparison.OrdinalIgnoreCase)>=0)??Find(clips,"punch"),"Attacking");
                }
                animator.runtimeAnimatorController=controller;animator.applyRootMotion=false;
                if(obj.GetComponentInChildren<SkinnedMeshRenderer>()==null)throw new Exception("Skinned mesh missing: "+path);
                PrefabUtility.SaveAsPrefabAsset(obj,Root+"/"+role+".prefab");
                Debug.Log("Prepared "+role+" with "+clips.Length+" animation clips.");
            }
            finally{UnityEngine.Object.DestroyImmediate(obj);}
        }
        private static AnimationClip Find(AnimationClip[] clips,string term)=>clips.FirstOrDefault(c=>c.name.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0);
        private static void AddState(AnimatorStateMachine sm,AnimatorState locomotion,string name,AnimationClip clip,string condition)
        {
            if(clip==null)return;
            var state=sm.AddState(name);state.motion=clip;
            var enter=sm.AddAnyStateTransition(state);enter.canTransitionToSelf=false;enter.hasExitTime=false;enter.duration=.1f;if(condition=="Flying"||condition=="Hovering")enter.AddCondition(AnimatorConditionMode.IfNot,0,"Attacking");enter.AddCondition(AnimatorConditionMode.If,0,condition);
            var exit=state.AddTransition(locomotion);exit.hasExitTime=false;exit.duration=.15f;exit.AddCondition(AnimatorConditionMode.IfNot,0,condition);
        }
    }
}
