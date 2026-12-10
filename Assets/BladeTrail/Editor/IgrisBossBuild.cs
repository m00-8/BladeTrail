using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail.Editors
{
    public static class IgrisBossBuild
    {
        const string Folder="Assets/BladeTrail/Boss/Gatekeeper/";
        const string MeshPath=Folder+"CourtArmour.asset",MaterialPath=Folder+"CourtSteel.mat";
        const string Prefab="Assets/Warrior/Art/Resources/TrailCharacters/Gatekeeper.prefab";
        static readonly string[] Names={"Root","Pelvis","Spine","Chest","Neck","Head","Cape","UpperArm.L",
            "Forearm.L","Hand.L","UpperArm.R","Forearm.R","Hand.R","Thigh.L","Shin.L","Foot.L",
            "Thigh.R","Shin.R","Foot.R","CrestSpring","CrestFall","CrestEnds","MantleFold","MantleHem",
            "CrestLeft","CrestRight","MantleLeft","MantleRight"};
        static readonly int[] Parents={5,19,20,6,22,20,20,22,22};
        static readonly Vector3[] Pivots={new Vector3(0,2.252f,-.019f),new Vector3(-.045f,2.235f,-.24f),
            new Vector3(-.13f,1.78f,-.34f),new Vector3(0,1.49f,-.16f),new Vector3(0,.88f,-.23f),
            new Vector3(-.22f,1.76f,-.50f),new Vector3(.04f,1.76f,-.49f),
            new Vector3(-.30f,.91f,-.28f),new Vector3(.30f,.91f,-.28f)};
        static SkinnedMeshRenderer Armour(GameObject rig)
        {
            return Array.Find(rig.GetComponentsInChildren<SkinnedMeshRenderer>(true),r=>r.name=="GK_Armour");
        }
        public static void Apply(GameObject rig)
        {
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            var material=AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if(!mesh || !material)throw new FileNotFoundException("Bake the Igris mesh and material before rebuilding the boss.");
            var skin=Armour(rig);var bones=new Transform[Names.Length];
            var transforms=rig.GetComponentsInChildren<Transform>(true);
            for(int i=0;i<19;i++)bones[i]=Array.Find(transforms,t=>t.name==Names[i]);
            var bind=mesh.bindposes;var springs=new Transform[Parents.Length];
            for(int j=0;j<springs.Length;j++){
                int i=19+j;var parent=bones[Parents[j]];
                var spring=parent.Find(Names[i]);
                if(!spring){spring=new GameObject(Names[i]).transform;spring.SetParent(parent,false);}
                Matrix4x4 local=bind[Parents[j]]*bind[i].inverse;
                spring.localPosition=local.GetColumn(3);spring.localRotation=local.rotation;spring.localScale=Vector3.one;
                bones[i]=springs[j]=spring;
            }
            skin.sharedMesh=mesh;skin.bones=bones;skin.sharedMaterial=material;skin.quality=SkinQuality.Bone2;
            // Bounds follow the source root bone, covering its original attack arcs and the trailing hem.
            var centre=bind[0].MultiplyPoint3x4(mesh.bounds.center);
            skin.localBounds=new Bounds(centre,new Vector3(4.8f,4.8f,4.8f));
            foreach(var other in rig.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if(other!=skin)UnityEngine.Object.DestroyImmediate(other);
            var motion=rig.GetComponent<IgrisRegalia>();
            if(!motion)motion=rig.AddComponent<IgrisRegalia>();
            motion.Bind(bones[5],bones[6],springs);
            var basis=rig.transform.worldToLocalMatrix*skin.transform.localToWorldMatrix;
            motion.BindSurface(Surface(mesh,bones,basis,false),Surface(mesh,bones,basis,true));
            IgrisMotionBake.Bind(rig,bones);
        }
        static IgrisRegalia.SurfacePoint[] Surface(Mesh mesh,Transform[] bones,Matrix4x4 basis,bool plume)
        {
            // Keep the extreme vertex of each longitudinal/lateral patch. These few
            // weighted points approximate the two facing surfaces at runtime.
            var picked=new Dictionary<int,int>();var scores=new Dictionary<int,float>();
            var vertices=mesh.vertices;var uv=mesh.uv;var weights=mesh.boneWeights;var bind=mesh.bindposes;
            for(int i=0;i<vertices.Length;i++){
                int tile=(int)(uv[i].x*4)+(uv[i].y<.5f?4:0);
                if(tile!=(plume?4:3))continue;
                float t=(Mathf.Repeat(uv[i].y*2,1)-.025f)/.95f;
                if(t<(plume?.37f:.10f))continue;
                var p=basis.MultiplyPoint3x4(vertices[i]);
                int patch=(int)(t*8)*3+(p.x<-.18f?0:p.x>.05f?2:1);
                float score=(p.z-.32f*p.y)*(plume?1:-1);
                if(!scores.TryGetValue(patch,out float last) || score>last){scores[patch]=score;picked[patch]=i;}
            }
            var points=new List<IgrisRegalia.SurfacePoint>(picked.Count);
            foreach(var i in picked.Values){
                var w=weights[i];int a=w.boneIndex0,b=w.boneIndex1;
                bool belowA=bones[a].IsChildOf(bones[20]),belowB=bones[b].IsChildOf(bones[20]);
                points.Add(new IgrisRegalia.SurfacePoint{first=bones[a],second=bones[b],
                    p=bind[a].MultiplyPoint3x4(vertices[i]),q=bind[b].MultiplyPoint3x4(vertices[i]),
                    blend=w.weight1,fallWeight=(belowA?w.weight0:0)+(belowB?w.weight1:0)});
            }
            return points.ToArray();
        }
        [MenuItem("Tools/Blade Trail/Bake Igris Boss")]
        static void BakeFromMenu() => Debug.Log(Bake());

        public static string Bake()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Exit Play mode before baking.");
            const string source="Library/IgrisWork/sculpt.bin";
            if(!File.Exists(source))throw new FileNotFoundException("Run Tools/Gatekeeper/sculpt_igris.py first.",source);
            var original=Armour(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Warrior/Art/Models/Gatekeeper.fbx"));
            var rig=PrefabUtility.LoadPrefabContents(Prefab);
            try{
                var skin=Armour(rig);
                var basis=rig.transform.worldToLocalMatrix*skin.transform.localToWorldMatrix;
                var inverse=basis.inverse;var bind=new Matrix4x4[Names.Length];
                var originalBones=original.bones;var originalBind=original.sharedMesh.bindposes;
                for(int i=0;i<19;i++)bind[i]=originalBind[Array.FindIndex(originalBones,b=>b.name==Names[i])];
                for(int j=0;j<Pivots.Length;j++)bind[19+j]=Matrix4x4.Translate(-Pivots[j])*basis;
                var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
                bool create=!mesh;if(create)mesh=new Mesh{name="Igris • court armour"};
                using(var reader=new BinaryReader(File.OpenRead(source))){
                    int count=reader.ReadInt32(),numIndices=reader.ReadInt32();
                    var v=new Vector3[count];var uv=new Vector2[count];var response=new Vector2[count];
                    var color=new Color32[count];var weights=new BoneWeight[count];
                    for(int i=0;i<count;i++){
                        v[i]=inverse.MultiplyPoint3x4(new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle()));
                        uv[i]=new Vector2(reader.ReadSingle(),reader.ReadSingle());response[i]=new Vector2(reader.ReadSingle(),reader.ReadSingle());
                        color[i]=new Color32(reader.ReadByte(),reader.ReadByte()==0?(byte)0:(byte)255,0,255);
                        int a=reader.ReadByte(),b=reader.ReadByte();float t=reader.ReadSingle();
                        weights[i]=new BoneWeight{boneIndex0=a,weight0=1-t,boneIndex1=b,weight1=t};
                    }
                    var indices=new int[numIndices];for(int i=0;i<indices.Length;i++)indices[i]=reader.ReadInt32();
                    mesh.Clear(false);mesh.vertices=v;mesh.uv=uv;mesh.uv2=response;mesh.colors32=color;
                    mesh.triangles=indices;mesh.bindposes=bind;mesh.boneWeights=weights;
                    mesh.RecalculateNormals();mesh.RecalculateBounds();
                }
                if(create)AssetDatabase.CreateAsset(mesh,MeshPath);else EditorUtility.SetDirty(mesh);
                var imp=(TextureImporter)AssetImporter.GetAtPath(Folder+"CourtSurfaces.png");
                imp.sRGBTexture=true;imp.mipmapEnabled=true;imp.wrapMode=TextureWrapMode.Clamp;imp.maxTextureSize=1024;
                imp.textureCompression=TextureImporterCompression.Compressed;
                var android=imp.GetPlatformTextureSettings("Android");android.overridden=true;android.maxTextureSize=1024;
                android.format=TextureImporterFormat.ASTC_6x6;imp.SetPlatformTextureSettings(android);imp.SaveAndReimport();
                var mat=AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
                if(!mat){mat=new Material(Shader.Find("BladeTrail/Gatekeeper/Court Steel")){name="Igris • garnet steel"};
                    AssetDatabase.CreateAsset(mat,MaterialPath);}
                mat.mainTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+"CourtSurfaces.png");EditorUtility.SetDirty(mat);
                AssetDatabase.SaveAssetIfDirty(mat);AssetDatabase.SaveAssetIfDirty(mesh);
                Apply(rig);PrefabUtility.SaveAsPrefabAsset(rig,Prefab);return mesh.vertexCount+" vertices, "+mesh.triangles.Length/3+" triangles";
            }finally{PrefabUtility.UnloadPrefabContents(rig);}
        }
    }
}
