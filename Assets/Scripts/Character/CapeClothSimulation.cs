using UnityEngine;

namespace OverPeakRecreation.Character
{
    /// <summary>
    /// Lightweight, mobile-oriented cape simulation using a small Verlet cloth grid.
    /// Place this on a cape mesh object parented to the character rig. The top edge is
    /// pinned to the supplied shoulder anchors; the generated mesh is local to this object.
    /// This is a visual approximation, not a full cloth solver.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class CapeClothSimulation : MonoBehaviour
    {
        [Header("Anchors")]
        [SerializeField] private Transform leftShoulder;
        [SerializeField] private Transform rightShoulder;

        [Header("Cape shape")]
        [SerializeField, Min(2)] private int columns = 7;
        [SerializeField, Min(2)] private int rows = 10;
        [SerializeField, Min(0.1f)] private float length = 1.25f;
        [SerializeField, Min(0.1f)] private float width = 0.9f;

        [Header("Motion")]
        [SerializeField] private Vector3 localGravity = new Vector3(0f, -9.81f, 0f);
        [SerializeField, Range(0f, 1f)] private float damping = 0.985f;
        [SerializeField, Min(0f)] private float windStrength = 1.4f;
        [SerializeField, Range(1, 8)] private int constraintIterations = 4;
        [SerializeField] private float flightWindMultiplier = 2.2f;

        private Vector3[,] positions;
        private Vector3[,] previous;
        private Vector3[] vertices;
        private int[] triangles;
        private Mesh mesh;
        private bool flying;

        private void Awake()
        {
            BuildMesh();
        }

        public void SetFlightState(bool isFlying, bool boosted)
        {
            flying = isFlying;
            windStrength = isFlying ? (boosted ? flightWindMultiplier * 1.5f : flightWindMultiplier) : 1.4f;
        }

        private void LateUpdate()
        {
            if (positions == null || leftShoulder == null || rightShoulder == null)
                return;

            Simulate(Time.deltaTime);
            UploadMesh();
        }

        private void BuildMesh()
        {
            columns = Mathf.Max(2, columns);
            rows = Mathf.Max(2, rows);

            positions = new Vector3[rows + 1, columns + 1];
            previous = new Vector3[rows + 1, columns + 1];
            vertices = new Vector3[(rows + 1) * (columns + 1)];
            triangles = new int[rows * columns * 6];

            int t = 0;
            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x < columns; x++)
                {
                    int a = y * (columns + 1) + x;
                    int b = a + columns + 1;
                    triangles[t++] = a;
                    triangles[t++] = b;
                    triangles[t++] = a + 1;
                    triangles[t++] = a + 1;
                    triangles[t++] = b;
                    triangles[t++] = b + 1;
                }
            }

            mesh = new Mesh { name = "Runtime Cape Cloth" };
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            GetComponent<MeshFilter>().sharedMesh = mesh;

            for (int y = 0; y <= rows; y++)
            {
                for (int x = 0; x <= columns; x++)
                {
                    Vector3 p = new Vector3((x / (float)columns - 0.5f) * width,
                        -length * y / rows, 0f);
                    positions[y, x] = transform.TransformPoint(p);
                    previous[y, x] = positions[y, x];
                }
            }
        }

        private void Simulate(float deltaTime)
        {
            Vector3 left = leftShoulder.position;
            Vector3 right = rightShoulder.position;
            float dt = Mathf.Clamp(deltaTime, 0f, 0.033f);
            Vector3 gravity = transform.TransformDirection(localGravity);
            Vector3 wind = -transform.forward * windStrength;

            for (int y = 1; y <= rows; y++)
            {
                for (int x = 0; x <= columns; x++)
                {
                    Vector3 current = positions[y, x];
                    Vector3 velocity = (current - previous[y, x]) * damping;
                    previous[y, x] = current;
                    positions[y, x] = current + velocity + (gravity + wind) * (dt * dt);
                }
            }

            for (int x = 0; x <= columns; x++)
            {
                float u = x / (float)columns;
                Vector3 anchor = Vector3.Lerp(left, right, u);
                positions[0, x] = anchor;
                previous[0, x] = anchor;
            }

            float horizontalRest = width / columns;
            float verticalRest = length / rows;
            for (int iteration = 0; iteration < constraintIterations; iteration++)
            {
                for (int y = 0; y <= rows; y++)
                {
                    for (int x = 0; x <= columns; x++)
                    {
                        if (x < columns)
                            Constrain(y, x, y, x + 1, horizontalRest);
                        if (y < rows)
                            Constrain(y, x, y + 1, x, verticalRest);
                    }
                }

                for (int x = 0; x <= columns; x++)
                {
                    float u = x / (float)columns;
                    Vector3 anchor = Vector3.Lerp(left, right, u);
                    positions[0, x] = anchor;
                }
            }
        }

        private void Constrain(int y1, int x1, int y2, int x2, float restLength)
        {
            Vector3 delta = positions[y2, x2] - positions[y1, x1];
            float distance = delta.magnitude;
            if (distance < 0.0001f) return;

            Vector3 correction = delta * ((distance - restLength) / distance);
            bool firstPinned = y1 == 0;
            bool secondPinned = y2 == 0;

            if (firstPinned && !secondPinned)
                positions[y2, x2] -= correction;
            else if (!firstPinned && secondPinned)
                positions[y1, x1] += correction;
            else if (!firstPinned && !secondPinned)
            {
                positions[y1, x1] += correction * 0.5f;
                positions[y2, x2] -= correction * 0.5f;
            }
        }

        private void UploadMesh()
        {
            int index = 0;
            for (int y = 0; y <= rows; y++)
            {
                for (int x = 0; x <= columns; x++)
                    vertices[index++] = transform.InverseTransformPoint(positions[y, x]);
            }

            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        private void OnDestroy()
        {
            if (mesh != null)
            {
                if (Application.isPlaying) Destroy(mesh);
                else DestroyImmediate(mesh);
            }
        }
    }
}
