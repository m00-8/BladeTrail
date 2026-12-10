using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class AbyssModelBake
{
    const string folder="Assets/BladeTrail/Jobs/Rogue/";
    static Vector3 V(BinaryReader r)=>new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
    static int[] Indices(BinaryReader r){var a=new int[r.ReadInt32()];for(int i=0;i<a.Length;i++)a[i]=r.ReadInt32();return a;}
    public static string Build()
    {
        string asset=folder+"Models/AbyssRegalia.asset", prefab=folder+"Resources/ShadowAssassin/AbyssRevenant.prefab";
        var root=new GameObject("Abyss Revenant");
        try{
            using(var r=new BinaryReader(File.OpenRead("Library/AbyssReview/model.bin"))){
                var bones=new Transform[r.ReadInt32()];var bind=new Matrix4x4[bones.Length];
                for(int i=0;i<bones.Length;i++){
                    bones[i]=new GameObject(r.ReadString()).transform;int parent=r.ReadInt32();
                    bones[i].SetParent(parent<0?root.transform:bones[parent],false);bones[i].position=V(r);
                    bind[i]=bones[i].worldToLocalMatrix;
                }
                int n=r.ReadInt32();var points=new Vector3[n];var colors=new Color32[n];var response=new Vector2[n];var uv=new Vector2[n];var weights=new BoneWeight[n];
                var wind=new Vector2[n];
                for(int i=0;i<n;i++){
                    points[i]=V(r);colors[i]=new Color32(r.ReadByte(),r.ReadByte(),r.ReadByte(),255);
                    response[i]=new Vector2(r.ReadSingle(),r.ReadSingle());uv[i]=new Vector2(r.ReadSingle(),r.ReadSingle());
                    int a=r.ReadByte(),b=r.ReadByte();float blend=r.ReadSingle();
                    weights[i]=new BoneWeight{boneIndex0=a,weight0=1-blend,boneIndex1=b,weight1=blend};
                    if(bones[a].name=="Train" || bones[a].name=="Hem")
                        wind[i]=new Vector2(points[i].x*12,Mathf.Clamp01(1.15f-points[i].y));
                }
                var existing=AssetDatabase.LoadMainAssetAtPath(asset) as Mesh;
                var mesh=existing?existing:new Mesh{name="Abyss • tailored regalia"};
                mesh.Clear(false);mesh.vertices=points;mesh.colors32=colors;mesh.uv=uv;mesh.uv2=response;mesh.uv3=wind;
                mesh.triangles=Indices(r);mesh.bindposes=bind;mesh.boneWeights=weights;
                mesh.RecalculateNormals();mesh.RecalculateBounds();
                var mantleIndices=Indices(r);var positions=new List<Vector3>();var remap=new Dictionary<int,int>();
                for(int i=0;i<mantleIndices.Length;i++){
                    int k=mantleIndices[i];if(!remap.TryGetValue(k,out int v)){v=positions.Count;remap[k]=v;positions.Add(points[k]);}mantleIndices[i]=v;
                }
                var ghost=new Mesh{name="Abyss • cloak imprint",vertices=positions.ToArray(),triangles=mantleIndices};ghost.RecalculateNormals();ghost.RecalculateBounds();
                var skin=root.AddComponent<SkinnedMeshRenderer>();skin.sharedMesh=mesh;skin.bones=bones;skin.rootBone=bones[0];skin.quality=SkinQuality.Bone2;
                skin.shadowCastingMode=ShadowCastingMode.Off;skin.receiveShadows=false;skin.localBounds=new Bounds(new Vector3(0,.06f,0),new Vector3(2.1f,2.45f,2.1f));
                var material=new Material(Resources.Load<Shader>("ShadowAssassin/Revenant")){name="Abyss • obsidian and amethyst"};skin.sharedMaterial=material;
                var vapor=Resources.Load<Texture2D>("ShadowAssassin/SpiritFlow");material.SetTexture("_Vapor",vapor);
                var shape=new GameObject("WakeShape");shape.transform.SetParent(root.transform,false);shape.AddComponent<MeshFilter>().sharedMesh=ghost;
                // Rebuild in place so prefab overrides and existing mesh references keep their file IDs.
                if(existing)
                {
                    var parts=AssetDatabase.LoadAllAssetsAtPath(asset);
                    var wake=System.Array.Find(parts,o=>o is Mesh && o!=existing) as Mesh;
                    var finish=System.Array.Find(parts,o=>o is Material) as Material;
                    if(!wake || !finish)throw new InvalidDataException("The regalia asset is missing its cloak imprint or material.");
                    wake.Clear(false);wake.vertices=ghost.vertices;wake.triangles=ghost.triangles;
                    wake.RecalculateNormals();wake.RecalculateBounds();
                    EditorUtility.SetDirty(existing);EditorUtility.SetDirty(wake);
                    finish.SetTexture("_Vapor",vapor);EditorUtility.SetDirty(finish);
                    skin.sharedMesh=existing;skin.sharedMaterial=finish;shape.GetComponent<MeshFilter>().sharedMesh=wake;
                    Object.DestroyImmediate(ghost);Object.DestroyImmediate(material);
                    mesh=existing;ghost=wake;
                }
                else
                {
                    AssetDatabase.CreateAsset(mesh,asset);AssetDatabase.AddObjectToAsset(ghost,mesh);AssetDatabase.AddObjectToAsset(material,mesh);
                }
                PrefabUtility.SaveAsPrefabAsset(root,prefab);AssetDatabase.SaveAssets();
                return AbyssSpiritBake.Build();
            }
        }finally{Object.DestroyImmediate(root);}
    }
}
