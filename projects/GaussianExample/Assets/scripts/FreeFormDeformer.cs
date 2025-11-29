using UnityEngine;
using System;
//using System.Diagnostics;
//using System.Windows.Media;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Unity.Mathematics;
using System.IO;
using System.Text;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using UnityEditor;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using System.Diagnostics;



/// <summary>
/// Helper class that represents a parameterized vertex
/// </summary>
public class Vector3Param
{
    public int correspondingIdx = 0;
    ///bernstein polynomial packing 
    public List<List<float>> bernPolyPack;

    ///Point after applying s,t,u to p0, should result in original point
    public Vector3 p = Vector3.zero;

    ///Origin
    public Vector3 p0 = Vector3.zero;

    ///Distances along S/T/U axes
    public float s, t, u;

    public Vector3Param()
    {
        s = 0.0f;
        t = 0.0f;
        u = 0.0f;
    }

    public Vector3Param(Vector3Param v)
    {
        s = v.s;
        t = v.t;
        u = v.u;
        p = v.p;
        p0 = v.p0;
    }

};
/// <summary>
/// Free form deformation class
/// 
/// Based off of the paper 'Free-Form Deformation of Solid Geometric Models'[1] this class
/// creates a system of control points that can deform a mesh as if that mesh was embedded
/// in a flexible parallelpiped.
/// 
/// Confused?  Yeah, who uses the term parallelpiped.  The idea is to create a uniformly spaced
/// grid of control points around some mesh.  Each control point has some effect on the mesh, like
/// bone weighting in animation.  The effect each control point has is directly proportional to the
/// total number of control points in the entire grid, each exerts some control.
/// 
/// [1] - http://pages.cpsc.ucalgary.ca/~blob/papers/others/ffd.pdf
/// </summary>
public class FreeFormDeformer : MonoBehaviour
{
    public bool debugCPDraw = false;
    public bool debugSPDraw = false;
    //generate control point object or not
    public float radius = 0f;
    public bool makeCPObject = false;


    //if true, generate inverse and save
    public bool computeInverse = true;
    //if true, read inverse from txt
    public bool readInverse = false;
    public string inverseMappingName;
    /*public string bytesFilePath;*/

    ////Direct manipulation///////////
    //public bool useDirectManipulation=false;
    //private float[,] localMapping;
    //List<int> localIndex = new List<int>();
    //public GameObject targetPointArea;
    //private float[,] inverseDirectMapping;




    private Vector3[,,] originalControlPoints;

    //for debug
    //public Vector3[] displacements;

    //for text functions
    private StreamWriter outputFile;


    //mapping parameter
    public float[,] mapping;
    public float[,] inverseMapping;

    //for local update
    //public bool localFFD=false;
    //public GameObject specificArea;

    public bool parallel = false;

    /// <summary>
    /// Allow FixedUpdate to modify the mesh.
    /// </summary>
    public bool updateMeshOrCP = false;

    // for RMS check
    public bool RMSCheck = false;

    /// <summary>
    /// Target to be morphed
    /// </summary>
    /*public Mesh morphTarget = null;

    /// <summary>
    /// Target to be filtered (assumed to contain a meshfilter and valid mesh)
    /// </summary>
    public MeshFilter MorphTargetFilter = null;*/


    /// <summary>
    /// Game object to represent a control point.  Can be anything really, I suggest spheres.
    /// </summary>
    public GameObject ControlPointPrefab;

    /// <summary>
    /// Local coordinate system
    /// </summary>
    Vector3 S, T, U;

    /// <summary>
    /// Number of controls for S, T, & U respectively.  (L,M, and N MUST be >= 1)
    /// </summary>
    public int L = 1, M = 1, N = 1;

    /// <summary>
    /// Time elapsed since last update
    /// </summary>
    float elapsedTime = 0.0f;
    float elapsedAnimationTime = 0.0f;
    int animationDirection = 1;

    /// <summary>
    /// Grid of controls points. Stored as 3D grid for easier because width,height, and depth can randomly vary. 
    /// </summary>
    GameObject[,,] controlPoints; //Defined in world coordinate
    public int nbControlPoints;
    public Vector3[,,] controlPointsVector; //it should be defined in local coordinate
    bool[,,] updateFlag;


    /// <summary>
    /// Original vertices from morphTarget
    /// </summary>
    Vector3[] originalVertices; //Defined in local coordinate
    Vector3[] localVertices; //Defined in local coordinate
    int[] originalTri;

    /// <summary>
    /// Current updated vertices for morphTarget
    /// </summary>
    Vector3[] transformedVertices;


    /// <summary>
    /// Vertex parameters
    /// 
    /// Each vertex is given a set of parameters that will define
    /// its final position based on a local coordinate system.
    /// </summary>
    List<Vector3Param> vertexParams = new List<Vector3Param>();

    public string m_bytesFilePath;
    public int m_offSet;
    public int m_dataSize;
    public Vector3[] vertices;
    public Vector3[] tmp_vertices;
    public int n = 0;
    public int floatCount;
    public int verticesCount;
    public float[] floatData;
    Vector3[] worldPositions;
    Vector3 origin;
    Vector3 worldmin;


    public FreeFormDeformer()
    {
        //Debug.Log("FFD Create");
    }

    public float[,] GetMapping()
    {
        return mapping;
    }

    //public float[,]* GetInverseMappingAddress()
    //{
    //    return &inverseMapping;
    //}

    //public float[,]* GetMappingAddress()
    //{
    //    return &mapping;
    //}

    public float[,] GetInverseMapping()
    {
        return inverseMapping;
    }

    public void setLMN(int l, int m, int n)
    {
        L = l;
        M = m;
        N = n;
    }
    private void SetTextFile(string name)
    {
        //make a text file if there is the same file, then delete it and create new one
        FileStream fs = new FileStream(@"Assets/GaussianAssets/check/" + name + ".txt", FileMode.Create);
        outputFile = new StreamWriter(fs);
        UnityEngine.Debug.Log("Make a text for inverse mapping");
    }

    public void setVariables(Vector3[] vertices)//
    {

        originalVertices = vertices;//local 이다 -> 그래서 원점에만 뜨는 것
        ApplyRotation(originalVertices, transform.rotation);
        transformedVertices = new Vector3[originalVertices.Length];
        transformedVertices = originalVertices;
    }
    /*public void setVariables(MeshFilter _meshFilter)//
    {
        MorphTargetFilter = _meshFilter;
        morphTarget = MorphTargetFilter.mesh;
        originalVertices = morphTarget.vertices; //local 이다 -> 그래서 원점에만 뜨는 것
        transformedVertices = new Vector3[originalVertices.Length];
        transformedVertices = originalVertices;
        originalTri = morphTarget.triangles;
    }

    public void setVariables(Mesh _mesh)
    {
        morphTarget = _mesh;
        originalVertices = morphTarget.vertices; //local 이다
        transformedVertices = new Vector3[originalVertices.Length];
        transformedVertices = originalVertices;
        originalTri = morphTarget.triangles;
    }*/



    void Start()
    {
        using (FileStream fs = new FileStream("C:\\Users\\khs\\Desktop\\UnityGaussianSplatting\\projects\\GaussianExample\\Assets\\GaussianAssets\\" + m_bytesFilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            byte[] byteData = new byte[fs.Length];
            fs.Read(byteData, 0, byteData.Length);

            floatCount = byteData.Length / 4;
            verticesCount = floatCount / 3;// float는 4바이트이므로 데이터 길이를 4로 나눠야 함, Vector3이므로 3으로 더 나눠줌
            floatData = new float[floatCount];
            vertices = new Vector3[verticesCount];
            Vector3 min = new Vector3(Mathf.Infinity, Mathf.Infinity, Mathf.Infinity);
            Vector3 max = new Vector3(-Mathf.Infinity, -Mathf.Infinity, -Mathf.Infinity);

            for (int i = 0; i < floatCount; i++)
            {
                floatData[i] = BitConverter.ToSingle(byteData, i * 4);
                /*if (i < 5)
                {

                    UnityEngine.Debug.Log(": " + floatData[i]);
                }
*/

            }
            for (int j = 0; j < verticesCount; j++)
            {
                vertices[j] = new Vector3(floatData[3 * j], floatData[3 * j + 1], floatData[3 * j + 2]);
                
                /*if (j < 5)
                {
                    
                    UnityEngine.Debug.Log("vertices" + vertices[j]);
                    UnityEngine.Debug.Log(j + ": " + floatData[3 * j] + floatData[3 * j + 1] + floatData[3 * j + 2]);
                }*/


            }

            /*foreach (Vector3 v in vertices)
            {
                max = Vector3.Max(v, max);
                min = Vector3.Min(v, min);
            }
            origin = (max + min) / 2;
            worldmin = min;
            for (int i = 0; i < verticesCount; i++)
            {
                vertices[i] = vertices[i] - origin;
            }
            UnityEngine.Debug.Log("max, min:" + max + ", " + min+ ","+origin);*/

        }
        

        setVariables(vertices);
        

        initFFD(readInverse, computeInverse);

        if (RMSCheck)
        {
            //make a text file if there is the same file, then delete it and create new one
            FileStream fs = new FileStream(@"Data/posdifference.csv", FileMode.Create);
            outputFile = new StreamWriter(fs);
            UnityEngine.Debug.Log("Make a text file for recording");
        }

    }

    void ApplyRotation(Vector3[] vertices, Quaternion rotation)
    {
        for (int i = 0; i < vertices.Length; i++)
        {
            vertices[i] = rotation * vertices[i];
        }
    }

    void OnDestroy()
    {
        using (FileStream fs = new FileStream("C:\\Users\\khs\\Desktop\\UnityGaussianSplatting\\projects\\GaussianExample\\Assets\\GaussianAssets\\" + m_bytesFilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            fs.Seek(0, SeekOrigin.Begin);
            for (int i = 0; i < verticesCount; i++) // for 병렬 하면 안됨
            {
                byte[] newData1 = BitConverter.GetBytes(floatData[3*i]);
                byte[] newData2 = BitConverter.GetBytes(floatData[3*i+1]);
                byte[] newData3 = BitConverter.GetBytes(floatData[3*i+2]);
                fs.Seek(12 * i, SeekOrigin.Begin);
                fs.Write(newData1, 0, 4);
                fs.Seek(12 * i + 4, SeekOrigin.Begin);
                fs.Write(newData2, 0, 4);
                fs.Seek(12 * i + 8, SeekOrigin.Begin);
                fs.Write(newData3, 0, 4);
            }
            fs.Flush();
        }
    }

    public void initFFD(bool _localFFD, bool _useDirect, bool _readInverse, bool _computeInverse)
    {
        //makeCPObject = false;
        //localFFD = _localFFD;
        //useDirectManipulation = _useDirect;
        readInverse = _readInverse;
        computeInverse = _computeInverse;

        //Generate control points and paramters
        //if (!localFFD)
        {
            UnityEngine.Debug.Log("Generate parameter for all surface points");
            Parameterize();
        }
        //else
        //{
        //UnityEngine.Debug.Log("Generate parameter for local area");
        //LocalParameterize(specificArea);
        //}

        UnityEngine.Debug.Log("Number of Local params: " + vertexParams.Count);

        //Generate mapping matrix 
        GenerateMappingMatrix();

        //update only one time for init
        UpdateMesh();


        //if (useDirectManipulation)
        //{
        //    //Set local index
        //    SortTargetPoints(targetPointArea);

        //    //Generate local mapping
        //    GenerateLocalMappingMatrix();

        //    //Compute inverse
        //    inverseDirectMapping = Matrix.MatrixInverse(localMapping);

        //    //UnityEngine.Debug
        //    //SaveMatrix("InverseDirect", inverseDirectMapping);
        //    //inverseDirectMapping = MatrixComputation.MatrixInverse(localMapping);
        //}

        if (computeInverse)
        {
            //Generate Inverse Mapping for an efficient data transmission
            UnityEngine.Debug.Log("Start inverse computation");
            inverseMapping = Matrix.MatrixInverse(mapping);
            SaveMatrix(inverseMappingName, mapping);
            UnityEngine.Debug.Log(inverseMapping.GetLength(0) + " " + inverseMapping.GetLength(1));
            UnityEngine.Debug.Log("Done");
        }
        else if (readInverse)
        {
            UnityEngine.Debug.Log("Load inverse mapping");
            inverseMapping = LoadMatrix(inverseMappingName);
            UnityEngine.Debug.Log("Done");
        }
    }

    public void initFFD(bool _readInverse, bool _computeInverse)
    {
        readInverse = _readInverse;
        computeInverse = _computeInverse;

        //Generate control points and paramters
        UnityEngine.Debug.Log("Generate parameter for all surface points");
        Parameterize();
        UnityEngine.Debug.Log("Number of Local params: " + vertexParams.Count);

        //Generate mapping matrix 
        GenerateMappingMatrix();

        //update only one time for init
        UpdateMesh();


        if (computeInverse)
        {
            //Generate Inverse Mapping for an efficient data transmission
            UnityEngine.Debug.Log("Start inverse computation");
            /*inverseMapping = Matrix.MatrixInverse(mapping);
            SaveMatrix(inverseMappingName, inverseMapping);*/
            SaveMatrix(inverseMappingName, mapping);
            UnityEngine.Debug.Log(inverseMapping.GetLength(0) + " " + inverseMapping.GetLength(1));
            UnityEngine.Debug.Log("Done");
        }
        else if (readInverse)
        {
            UnityEngine.Debug.Log("Load inverse mapping");
            inverseMapping = LoadMatrix(inverseMappingName);
            UnityEngine.Debug.Log("Done");
        }
    }


    //void SortTargetPoints(GameObject targetArea)
    //{
    //    //Get bound
    //    Bounds bound = targetPointArea.GetComponent<Collider>().bounds;

    //    //
    //    for(int i=0;i<originalVertices.Length;i++)
    //    {
    //        //if a point is in the target area, set it as target points
    //        if(bound.Contains(transform.TransformPoint(originalVertices[i])))
    //        {
    //            localIndex.Add(i);
    //        }
    //    }
    //}

    /// <summary>
    /// Calculate a binomial coefficient using the multiplicative formula
    /// </summary>
    float binomialCoeff(int n, int k)
    {
        float total = 1.0f;
        for (int i = 1; i <= k; i++)
        {
            total *= (n - (k - i)) / (float)i;
        }
        return total;
    }

    /// <summary>
    /// Calculate a bernstein polynomial
    /// </summary>
    float bernsteinPoly(int n, int v, float x)
    {
        return binomialCoeff(n, v) * Mathf.Pow(x, (float)v) * Mathf.Pow((float)(1.0f - x), (float)(n - v));
    }

    /// <summary>
    /// Calculate local coordinates
    /// </summary>
    void calculateSTU(Vector3 max, Vector3 min)
    {
        S = new Vector3(max.x - min.x, 0.0f, 0.0f);
        T = new Vector3(0.0f, max.y - min.y, 0.0f);
        U = new Vector3(0.0f, 0.0f, max.z - min.z);
    }

    /// <summary>
    /// Calculate the trivariate bernstein polynomial as described by [1]
    /// 
    /// My method adapts [1] slightly by precalculating the BP coefficients and storing
    /// them in Vector3Param.  When it comes time to extract a world coordinate, 
    /// it's just a matter of summing up multiplications through each polynomial from eq (2).
    /// </summary>
    /// <links>
    ///  [1] - Method based on: http://pages.cpsc.ucalgary.ca/~blob/papers/others/ffd.pdf
    /// </links>
    /// <param name="p0">Origin of our coordinate system (where STU meet)</param>
    void calculateTrivariateBernsteinPolynomial(Vector3 p0)
    {
        Vector3 TcU = Vector3.Cross(T, U);
        Vector3 ScU = Vector3.Cross(S, U);
        Vector3 ScT = Vector3.Cross(S, T);

        float TcUdS = Vector3.Dot(TcU, S);
        float ScUdT = Vector3.Dot(ScU, T);
        float ScTdU = Vector3.Dot(ScT, U);

        //It is ineiffcient, all these computations have to be done in local area
        for (int v = 0; v < originalVertices.Length; v++)
        {
            Vector3 diff = originalVertices[v] - p0;

            Vector3Param tmp = new Vector3Param();
            tmp.correspondingIdx = v;
            tmp.s = Vector3.Dot(TcU, diff / TcUdS);
            tmp.t = Vector3.Dot(ScU, diff / ScUdT);
            tmp.u = Vector3.Dot(ScT, diff / ScTdU);
            tmp.p = p0 + (tmp.s * S) + (tmp.t * T) + (tmp.u * U);
            tmp.p0 = p0;
            tmp.bernPolyPack = new List<List<float>>();

            {   // Reserve room for each bernstein polynomial pack.
                tmp.bernPolyPack.Add(new List<float>(L));   //outer bernstein poly
                tmp.bernPolyPack.Add(new List<float>(M));   //middle bernstein poly
                tmp.bernPolyPack.Add(new List<float>(N));   //inner bernstein poly
            }

            {   // Pre-calculate bernstein polynomial expansion.  It only needs to be done once per parameterization
                // Mapping을 전체로 계산할 필요가 없음
                //원래 for문 -> 불필요한 Add
                /*for (int i = 0; i <= L; i++)
                {
                    for (int j = 0; j <= M; j++)
                    {
                        for (int k = 0; k <= N; k++)
                        {
                            tmp.bernPolyPack[2].Add(bernsteinPoly(N, k, tmp.u));
                        }
                        tmp.bernPolyPack[1].Add(bernsteinPoly(M, j, tmp.t));
                    }
                    tmp.bernPolyPack[0].Add(bernsteinPoly(L, i, tmp.s));
                }*/
                for (int i = 0; i <= L; i++)
                {

                    tmp.bernPolyPack[0].Add(bernsteinPoly(L, i, tmp.s));
                }
                for (int j = 0; j <= M; j++)
                {

                    tmp.bernPolyPack[1].Add(bernsteinPoly(M, j, tmp.t));
                }
                for (int k = 0; k <= N; k++)
                {
                    tmp.bernPolyPack[2].Add(bernsteinPoly(N, k, tmp.u));
                }
            }
            vertexParams.Add(tmp);
            if (Vector3.Distance(tmp.p, originalVertices[v]) > 0.001f)
            {
                //UnityEngine.UnityEngine.Debug.Log("Warning, mismatched parameterization");
            }
        }
    }


    void calculateTrivariateBernsteinPolynomialinLocalArea(Vector3 p0, Bounds bound)
    {
        Vector3 TcU = Vector3.Cross(T, U);
        Vector3 ScU = Vector3.Cross(S, U);
        Vector3 ScT = Vector3.Cross(S, T);

        float TcUdS = Vector3.Dot(TcU, S);
        float ScUdT = Vector3.Dot(ScU, T);
        float ScTdU = Vector3.Dot(ScT, U);

        //It is ineiffcient, all these computations have to be done in local area
        for (int v = 0; v < originalVertices.Length; v++)
        {

            if (bound.Contains(transform.TransformPoint(originalVertices[v])))
            {
                Vector3 diff = originalVertices[v] - p0;

                Vector3Param tmp = new Vector3Param();
                tmp.correspondingIdx = v;
                tmp.s = Vector3.Dot(TcU, diff / TcUdS);
                tmp.t = Vector3.Dot(ScU, diff / ScUdT);
                tmp.u = Vector3.Dot(ScT, diff / ScTdU);
                tmp.p = p0 + (tmp.s * S) + (tmp.t * T) + (tmp.u * U);
                tmp.p0 = p0;
                tmp.bernPolyPack = new List<List<float>>();

                {   // Reserve room for each bernstein polynomial pack.
                    tmp.bernPolyPack.Add(new List<float>(L));   //outer bernstein poly
                    tmp.bernPolyPack.Add(new List<float>(M));   //middle bernstein poly
                    tmp.bernPolyPack.Add(new List<float>(N));   //inner bernstein poly
                }

                {   // Pre-calculate bernstein polynomial expansion.  It only needs to be done once per parameterization
                    // Mapping을 전체로 계산할 필요가 없음
                    for (int i = 0; i <= L; i++)
                    {
                        for (int j = 0; j <= M; j++)
                        {
                            for (int k = 0; k <= N; k++)
                            {
                                tmp.bernPolyPack[2].Add(bernsteinPoly(N, k, tmp.u));
                            }
                            tmp.bernPolyPack[1].Add(bernsteinPoly(M, j, tmp.t));
                        }
                        tmp.bernPolyPack[0].Add(bernsteinPoly(L, i, tmp.s));
                    }
                }
                vertexParams.Add(tmp);
                if (Vector3.Distance(tmp.p, originalVertices[v]) > 0.001f)
                {
                    //UnityEngine.Debug.Log("Warning, mismatched parameterization");
                }
            }
        }
    }

    public void SaveMatrix(string name, float[,] matrix)
    {
        SetTextFile(name);

        StringBuilder Info = new StringBuilder();

        Info.Append(matrix.GetLength(0)).Append(" ").Append(matrix.GetLength(1));
        outputFile.WriteLine(Info.ToString());

        for (int i = 0; i < matrix.GetLength(0); i++)
        {
            StringBuilder sb = new StringBuilder();

            for (int j = 0; j < matrix.GetLength(1); j++)
            {
                sb.Append(matrix[i, j]).Append(" ");
            }

            outputFile.WriteLine(sb.ToString());
        }

        outputFile.Close();

    }

    public float[,] LoadMatrix(string name)
    {
        string[] lines = File.ReadAllLines(@"Data/" + name + ".txt");
        var pt = lines[0].Split(" "[0]);
        float[,] matrix = new float[int.Parse(pt[0]), int.Parse(pt[1])];
        //UnityEngine.Debug.Log(pt[0] + " " + pt[1]);
        //UnityEngine.Debug.Log(lines.Length);
        for (int i = 1; i < lines.Length; i++)
        {
            //UnityEngine.Debug.Log(lines[i]);
            var data = lines[i].Split(" "[0]);
            //UnityEngine.Debug.Log(data.Length);
            for (int j = 0; j < data.Length - 1; j++)
            {
                matrix[i - 1, j] = float.Parse(data[j]);
                //UnityEngine.Debug.Log(data[j]);
            }
        }

        return matrix;
    }

    /// <summary>
    /// Parameterize morphTarget's vertices
    /// </summary>
    void Parameterize()
    {
        //local values
        Vector3 min = new Vector3(Mathf.Infinity, Mathf.Infinity, Mathf.Infinity);
        Vector3 max = new Vector3(-Mathf.Infinity, -Mathf.Infinity, -Mathf.Infinity);
        foreach (Vector3 v in originalVertices)
        {
            max = Vector3.Max(v, max);
            min = Vector3.Min(v, min);
        }

        //UnityEngine.Debug.Log(min);
        //UnityEngine.Debug.Log(max);

        calculateSTU(max, min);
        calculateTrivariateBernsteinPolynomial(min);
        createControlPoints(min);
    }

    void LocalParameterize(GameObject localArea)
    {
        Bounds bound = localArea.GetComponent<Collider>().bounds;
        Vector3 min = bound.min;
        Vector3 max = bound.max;

        //need to transform world to local coordinate
        min = transform.InverseTransformPoint(min);
        max = transform.InverseTransformPoint(max);


        //min max는 잘됨
        calculateSTU(max, min);
        calculateTrivariateBernsteinPolynomialinLocalArea(min, bound);
        createControlPoints(min);
    }


    /// <summary>
    /// Create grid of control points.
    /// </summary>
    void createControlPoints(Vector3 origin)
    {
        nbControlPoints = 0;
        controlPoints = new GameObject[L + 1, M + 1, N + 1];
        controlPointsVector = new Vector3[L + 1, M + 1, N + 1];
        originalControlPoints = new Vector3[L + 1, M + 1, N + 1];

        for (int i = 0; i <= L; i++)
        {
            for (int j = 0; j <= M; j++)
            {
                for (int k = 0; k <= N; k++)
                {
                    nbControlPoints++;
                    if (makeCPObject)
                    {
                        controlPoints[i, j, k] = createControlPoint(origin, i, j, k);
                        originalControlPoints[i, j, k] = controlPoints[i, j, k].transform.localPosition;
                    }
                    else
                    {
                        //generate points in local coordinate
                        controlPointsVector[i, j, k] = createControlPointVector(origin, i, j, k);
                        originalControlPoints[i, j, k] = controlPointsVector[i, j, k];
                    }
                }
            }
        }
        
    }

    /// <summary>
    /// Create a single control point.
    /// </summary>
    /// 

    GameObject createControlPoint(Vector3 p0, int i, int j, int k)
    {
        Vector3 position = p0 + (i / (float)L * S) + (j / (float)M * T) + (k / (float)N * U);/* // this position is defined in local coordinate
        position = transform.TransformPoint(position); //Convert it in from local to world*/
        GameObject go = (GameObject)Instantiate(ControlPointPrefab, position, Quaternion.identity); //generate it in world coordinate

        /*go.transform.parent = transform;
        go.transform.position = position;*/
        return go;
    }

    Vector3 createControlPointVector(Vector3 p0, int i, int j, int k)
    {
        Vector3 position = p0 + (i / (float)L * S) + (j / (float)M * T) + (k / (float)N * U);

        return position;
    }

    /// <summary>
    /// Convert parameterized vertex into a world coordinate
    /// </summary>
    Vector3 getWorldVector3(Vector3Param r)
    {
        int l = L;
        int m = M;
        int n = N;

        Vector3 tS = Vector3.zero;
        for (int i = 0; i <= l; i++)
        {

            Vector3 tM = Vector3.zero;
            for (int j = 0; j <= m; j++)
            {

                Vector3 tK = Vector3.zero;
                for (int k = 0; k <= n; k++)
                {
                    if (makeCPObject)
                    {
                        tK += r.bernPolyPack[2][k] * controlPoints[i, j, k].transform.localPosition;
                    }
                    else
                    {
                        tK += r.bernPolyPack[2][k] * controlPointsVector[i, j, k];
                    }

                }
                tM += r.bernPolyPack[1][j] * tK;
            }
            tS += r.bernPolyPack[0][i] * tM;
        }
        return tS;
    }

    Vector3 getWorldOriVector3(Vector3Param r)
    {
        int l = L;
        int m = M;
        int n = N;

        Vector3 tS = Vector3.zero;
        for (int i = 0; i <= l; i++)
        {
            Vector3 tM = Vector3.zero;
            for (int j = 0; j <= m; j++)
            {
                Vector3 tK = Vector3.zero;
                for (int k = 0; k <= n; k++)
                {
                    tK += r.bernPolyPack[2][k] * originalControlPoints[i, j, k];
                }
                tM += r.bernPolyPack[1][j] * tK;
            }
            tS += r.bernPolyPack[0][i] * tM;
        }
        return tS;
    }


    Vector3 getWorldVector3forParallel(Vector3Param r)
    {
        int l = L;
        int m = M;
        int n = N;

        Vector3 tS = Vector3.zero;
        for (int i = 0; i <= l; i++)
        {

            Vector3 tM = Vector3.zero;
            for (int j = 0; j <= m; j++)
            {

                Vector3 tK = Vector3.zero;
                for (int k = 0; k <= n; k++)
                {
                    tK += r.bernPolyPack[2][k] * controlPointsVector[i, j, k];
                }
                tM += r.bernPolyPack[1][j] * tK;
            }
            tS += r.bernPolyPack[0][i] * tM;
        }
        return tS;
    }

    public Vector3 getWorldVector3forParallelMapping(int idx)
    {
        int l = L;
        int m = M;
        int n = N;

        Vector3 vec = Vector3.zero;
        for (int i = 0; i <= l; i++)
        {
            for (int j = 0; j <= m; j++)
            {
                for (int k = 0; k <= n; k++)
                {
                    int index = i * ((n + 1) * (m + 1)) + j * (n + 1) + k;
                    vec += mapping[idx, index] * controlPointsVector[i, j, k];
                }
            }
        }
        return vec;

    }

    Vector3 getWorldOriVector3forParallelMapping(int idx)
    {
        int l = L;
        int m = M;
        int n = N;

        Vector3 vec = Vector3.zero;
        for (int i = 0; i <= l; i++)
        {
            for (int j = 0; j <= m; j++)
            {
                for (int k = 0; k <= n; k++)
                {
                    int index = i * ((n + 1) * (m + 1)) + j * (n + 1) + k;
                    vec += mapping[idx, index] * originalControlPoints[i, j, k];
                }
            }
        }
        return vec;

    }

    Vector3 getWorldVector3forParallelMapping(int idx, Vector3[] cp)
    {

        Vector3 vec = Vector3.zero;
        for (int i = 0; i < cp.Length; i++)
        {
            vec += mapping[idx, i] * cp[i];
        }
        return vec;
    }

    public Vector3 computeControlPointfromInverseMapping(int idx)
    {
        transformedVertices = vertices; //Local variables

        Vector3 vec = Vector3.zero;


        for (int i = 0; i < vertexParams.Count; i++)
        {
            vec += inverseMapping[idx, i] * transformedVertices[vertexParams[i].correspondingIdx];
        }

        return vec;
    }

    Vector3 computeControlPointDisplacementfromInverseMapping(int idx)
    {
        transformedVertices = vertices; //Local variables

        Vector3 dis = Vector3.zero;


        for (int i = 0; i < vertexParams.Count; i++)
        {
            dis += inverseMapping[idx, i] * (transformedVertices[vertexParams[i].correspondingIdx] - originalVertices[vertexParams[i].correspondingIdx]);
        }

        return dis;
    }

    public void GenerateMappingMatrix()
    {
        int l = L;
        int m = M;
        int n = N;


        mapping = new float[vertexParams.Count, (L + 1) * (M + 1) * (N + 1)];
        UnityEngine.Debug.Log("Mapping size: " + (L + 1) * (M + 1) * (N + 1));



        Parallel.For(0, vertexParams.Count, verIdx =>
        {
            Vector3Param r = vertexParams[verIdx];
            for (int i = 0; i <= l; i++)
            {
                for (int j = 0; j <= m; j++)
                {

                    for (int k = 0; k <= n; k++)
                    {
                        int index = i * ((n + 1) * (m + 1)) + j * (n + 1) + k;
                        mapping[verIdx, index] = r.bernPolyPack[0][i] * r.bernPolyPack[1][j] * r.bernPolyPack[2][k];
                    }
                }
            }
        });
    }


    //void GenerateLocalMappingMatrix()
    //{

    //    //Debug.Log("Mapping size: " + (L + 1) * (M + 1) * (N + 1));

    //    localMapping = new float[localIndex.Count, nbControlPoints];

    //    for(int i=0;i<localIndex.Count;i++)
    //    {
    //        for(int j=0;j<nbControlPoints;j++)
    //        {
    //            localMapping[i, j] = mapping[localIndex[i], j];
    //        }
    //    }
    //}



    void UpdateControlPointsFromObject()
    {
        for (int i = 0; i <= L; i++)
        {
            for (int j = 0; j <= M; j++)
            {
                for (int k = 0; k <= N; k++)
                {
                    controlPointsVector[i, j, k] = controlPoints[i, j, k].transform.localPosition - origin;
                }
            }
        }
        // ControlPointsVector 저장
        SaveControlPointsVector("C:\\Users\\khs\\Desktop\\UnityGaussianSplatting\\projects\\GaussianExample\\Assets\\GaussianAssets\\check\\ControlPointsVector.txt");
    }

    void SaveControlPointsVector(string filename)
    {
        using (StreamWriter sw = new StreamWriter(filename))
        {
            sw.WriteLine(27 + " " + 3); // Dimensions

            for (int i = 0; i <= L; i++)
            {
                for (int j = 0; j <= M; j++)
                {
                    for (int k = 0; k <= N; k++)
                    {
                        Vector3 point = controlPointsVector[i, j, k];
                        sw.WriteLine($"{point.x} {point.y} {point.z}");
                    }
                }
            }
        }
    }

    public void UpdateCPfromSurface()
    {
        int index = 0;
        for (int i = 0; i < controlPointsVector.GetLength(0); i++)
        {
            for (int j = 0; j < controlPointsVector.GetLength(1); j++)
            {
                for (int k = 0; k < controlPointsVector.GetLength(2); k++)
                {
                    //Debug.Log(index);
                    Vector3 pos = computeControlPointfromInverseMapping(index++);
                    controlPointsVector[i, j, k] = pos;
                }
            }
        }
    }

    public void UpdateVertices()
    {
        Stopwatch stopwatch = new Stopwatch(); // Stopwatch 인스턴스 생성

        string path = "C:\\Users\\khs\\Desktop\\UnityGaussianSplatting\\projects\\GaussianExample\\Assets\\GaussianAssets\\" + m_bytesFilePath;
        try
        {
            stopwatch.Start(); // 시간 측정 시작
            // _pos.bytes 파일을 엽니다.
            using (FileStream fs = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                fs.Seek(0, SeekOrigin.Begin);
                for (int i = 0; i < verticesCount; i++) // for 병렬 하면 안됨
                {
                    byte[] newData1 = BitConverter.GetBytes(vertices[i].x);
                    byte[] newData2 = BitConverter.GetBytes(vertices[i].y);
                    byte[] newData3 = BitConverter.GetBytes(vertices[i].z);
                    fs.Seek(12 * i, SeekOrigin.Begin);
                    fs.Write(newData1, 0, 4);
                    fs.Seek(12 * i + 4, SeekOrigin.Begin);
                    fs.Write(newData2, 0, 4);
                    fs.Seek(12 * i + 8, SeekOrigin.Begin);
                    fs.Write(newData3, 0, 4);
                }
                fs.Flush();
            }
            stopwatch.Stop();
            AssetDatabase.Refresh();

            // 시간 측정 종료

           

            // 실행 시간을 로그에 출력
            UnityEngine.Debug.Log("UpdateVertices 실행 시간: " + stopwatch.ElapsedMilliseconds + "ms");
            string logPath = "C:\\Users\\khs\\Desktop\\UnityGaussianSplatting\\projects\\GaussianExample\\Assets\\GaussianAssets\\/UpdateVerticesLog.txt";
            using (StreamWriter writer = new StreamWriter(logPath, true)) // 파일이 존재하면 끝에 추가
            {
                writer.WriteLine(stopwatch.ElapsedMilliseconds);
            }

        }
        catch (Exception ex)
        {
            UnityEngine.Debug.LogError("An error occurred while modifying data: " + ex.Message);
        }
    }
    public void UpdateMesh()
    {
        elapsedTime = 0.0f;


        if (parallel)
        {
            if (makeCPObject)
            {
                //for parallel computation, tranform needs to be converted to vector
                //From object update control points vector for parallel computation
                UpdateControlPointsFromObject();
            }

            //For debug
            int formax = vertexParams.Count;

            //Parallel.
            Parallel.For(0, formax, i =>
            {
                transformedVertices[i] = getWorldVector3forParallelMapping(i);

            });


        }
        else
        {
            //
            foreach (Vector3Param vp in vertexParams)
            {
                Vector3 p = getWorldVector3(vp);
                transformedVertices[vp.correspondingIdx] = p;
            }
        }

        vertices = transformedVertices;
        ApplyRotation(vertices, Quaternion.Inverse(transform.rotation));


        UpdateVertices();

        tmp_vertices = vertices;
        ApplyRotation(tmp_vertices, transform.rotation);
        string txtPath = "C:\\Users\\khs\\Desktop\\UnityGaussianSplatting\\projects\\GaussianExample\\Assets\\GaussianAssets\\check\\vertices.txt";
        // vertices를 텍스트 파일에 저장
        using (StreamWriter sw = new StreamWriter(txtPath))
        {
            /*sw.WriteLine(verticesCount);*/ // 벡터 개수
            for (int i = 0; i < verticesCount; i++)
            {
                Vector3 point = tmp_vertices[i];
                sw.WriteLine($" {point.x} {point.y} {point.z}");
            }
        }

        /*morphTarget.triangles = originalTri;
        morphTarget.RecalculateBounds();
        morphTarget.RecalculateNormals();*///-> mesh에 해당하는 코드같아서 주석처리
        /*morphTarget.Optimize();*/
    }

    public Vector3[] getOriginalVertices()
    {
        return originalVertices;
    }

    public void UpdateOriginalMesh()
    {
        elapsedTime = 0.0f;


        if (parallel)
        {
            if (makeCPObject)
            {
                //for parallel computation, tranform needs to be converted to vector
                UpdateControlPointsFromObject();
            }

            //For UnityEngine.Debug
            int formax = vertexParams.Count;

            //Parallel.
            Parallel.For(0, formax, i =>
            {
                originalVertices[vertexParams[i].correspondingIdx] = getWorldOriVector3forParallelMapping(i);
            });

        }
        else
        {
            //
            foreach (Vector3Param vp in vertexParams)
            {
                Vector3 p = getWorldOriVector3(vp);
                originalVertices[vp.correspondingIdx] = p;
            }


        }

    }


    void OnGUI()
    {
        // allowMeshUpdate = GUI.Toggle(new Rect(5, 5, 150, 25), allowMeshUpdate, "Allow Mesh Updates");
        // GUI.TextArea(new Rect(25, 25, 225, 225), "Controls\n--------\n- Left Click + Mouse Move: Rotate\n- Left Click on Points: Select Point\n- WASD: Translate X/Y\n- ZX: Zoom In/Out");
    }





    // Update is called once per frame
    void Update()
    {
        if (updateMeshOrCP)
        {
            //update surface vertices from control points
            UpdateMesh();
        }
        else
        {
            UpdateCPfromSurface();
        }

        //Debug RMS check
        if (RMSCheck)
        {
            float value = computeRMSerror();
            UnityEngine.Debug.Log(value);
            outputFile.WriteLine(value);
        }
    }

    //void UpdateCPfromDirectManipulation()
    //{
    //    //Get current vertices
    //    transformedVertices = morphTarget.vertices; //Local variables


    //    //Compute displacements of surface
    //    Vector3[] displacements = new Vector3[localIndex.Count];
    //    displacements = new Vector3[localIndex.Count];

    //    for (int i = 0; i < localIndex.Count; i++)
    //    {
    //        displacements[i] = transformedVertices[localIndex[i]] - originalVertices[localIndex[i]];
    //        if (displacements[i].magnitude < 0.001)
    //        {
    //            displacements[i] = new Vector3(0, 0, 0);
    //        }
    //    }


    //    //Compute displacements of Control points and then update
    //    int index = 0;
    //    for (int i = 0; i < controlPointsVector.GetLength(0); i++)
    //    {
    //        for (int j = 0; j < controlPointsVector.GetLength(1); j++)
    //        {
    //            for (int k = 0; k < controlPointsVector.GetLength(2); k++)
    //            {

    //                Vector3 dis = new Vector3(0, 0, 0);
    //                for (int l = 0; l < localIndex.Count; l++)
    //                {
    //                    dis += inverseDirectMapping[index, l] * displacements[l];
    //                }

    //                controlPointsVector[i, j, k] = originalControlPoints[i, j, k] + dis;
    //                index++;
    //            }
    //        }
    //    }


    //    //displacement 사용하지 말고
    //    //Compute displacements of Control points and then update
    //    //int index = 0;
    //    //for (int i = 0; i < controlPointsVector.GetLength(0); i++)
    //    //{
    //    //    for (int j = 0; j < controlPointsVector.GetLength(1); j++)
    //    //    {
    //    //        for (int k = 0; k < controlPointsVector.GetLength(2); k++)
    //    //        {

    //    //            Vector3 pos = new Vector3(0, 0, 0);
    //    //            for (int l = 0; l < localIndex.Count; l++)
    //    //            {
    //    //                pos += inverseDirectMapping[index, l] * transformedVertices[localIndex[l]];
    //    //            }

    //    //            controlPointsVector[i, j, k] = pos;
    //    //            index++;
    //    //        }
    //    //    }
    //    //}

    //}

    public List<Vector3> computeUpdatedCPFromSurface()
    {
        List<Vector3> surfacePoints = new List<Vector3>();
        surfacePoints.Clear();

        for (int i = 0; i < vertexParams.Count; i++)
        {
            Vector3 pos = getWorldVector3forParallelMapping(i);
            pos = transform.TransformPoint(pos);
            surfacePoints.Add(pos);
        }

        return surfacePoints;
    }

    public List<Vector3> getUpdatedSurface()
    {
        List<Vector3> surfacePoints = new List<Vector3>();
        surfacePoints.Clear();
        for (int i = 0; i < transformedVertices.Length; i++)
        {
            Vector3 pos = transformedVertices[i];
            pos = transform.TransformPoint(pos);
            surfacePoints.Add(pos);
        }

        return surfacePoints;
    }

    float computeRMSerror()
    {
        //return RMS position error in mm
        //Compute error and write
        //compute surface mesh from CP
        //vertex params은 매핑 마다 다름

        //CP로 부터 업데이트 된 surface 받아오기
        List<Vector3> surfacefromCP = computeUpdatedCPFromSurface();
        //걍 surface 받아오기
        List<Vector3> surface = getUpdatedSurface();

        //단위는 cm->mm
        //RMS
        float sum = 0;
        for (int i = 0; i < surfacefromCP.Count; i++)
        {
            sum += (surface[i] * 10 - surfacefromCP[i] * 10).sqrMagnitude;
        }
        sum /= surfacefromCP.Count;

        return Mathf.Sqrt(sum);
    }

    public virtual void OnDrawGizmosSelected()
    {
        Transform transform = this.transform;

        Vector3[] debugCP;
        if (controlPointsVector != null)
        {

            //show CP
            if (!makeCPObject && debugCPDraw)
            {
                Gizmos.color = Color.yellow;
                for (int i = 0; i < controlPointsVector.GetLength(0); i++)
                {
                    for (int j = 0; j < controlPointsVector.GetLength(1); j++)
                    {
                        for (int k = 0; k < controlPointsVector.GetLength(2); k++)
                        {
                            Vector3 pos = controlPointsVector[i, j, k]; //local variables
                            pos = transform.TransformPoint(pos); //convert
                            Gizmos.DrawSphere(pos, radius); //draw a sphere in world coordinate
                        }
                    }
                }
            }


            if (debugSPDraw)
            {


                if (computeInverse)
                {
                    ////역행렬로 구한 CP 확인
                    //Gizmos.color = Color.red;
                    //debugCP = new Vector3[controlPointsVector.Length];
                    //for (int i = 0; i < controlPointsVector.Length; i++)
                    //{
                    //    Vector3 pos = computeControlPointfromInverseMapping(i);
                    //    pos = transform.TransformPoint(pos);
                    //    debugCP[i] = pos;
                    //    Gizmos.DrawSphere(pos, radius);
                    //}

                    Gizmos.color = Color.blue;
                    //역행렬로 구한 CP로부터 구한 표면
                    List<Vector3> surfaces = computeUpdatedCPFromSurface();

                    for (int i = 0; i < surfaces.Count; i++)
                    {
                        Gizmos.DrawSphere(surfaces[i], radius * 0.1f);
                    }

                    UnityEngine.Debug.Log(computeRMSerror());

                }


                //UpdateOriginalMesh();
                //Gizmos.color = Color.green;
                //for (int i = 0; i < originalVertices.Length; i++)
                //{
                //    Vector3 pos = originalVertices[i];
                //    pos = transform.TransformPoint(pos);
                //    Gizmos.DrawSphere(pos, radius * 0.1f);
                //}


            }


        }
    }
}
