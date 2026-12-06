using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace DemoARPG
{
    /// <summary>Bakes a NavMesh from this object's child colliders at startup.</summary>
    [DefaultExecutionOrder(-1000)]
    public class NavMeshBootstrap : MonoBehaviour
    {
        public float agentRadius = 0.45f;
        NavMeshDataInstance instance;

        void Awake()
        {
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(transform, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = agentRadius;
            var bounds = new Bounds(Vector3.zero, new Vector3(500f, 50f, 500f));
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            instance = NavMesh.AddNavMeshData(data);
        }

        void OnDestroy() { instance.Remove(); }
    }
}
