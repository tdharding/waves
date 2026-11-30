using UnityEngine;

// TEST — drives the River Sonar Grid on the level select water (BranchWaterShader).
//
// The grid is drawn inside the water by the shader (RiverSonarGrid.hlsl): no grid mesh. This only
// pushes its settings as shader globals, every frame, so a shader reimport that wipes them comes
// back on the next frame. Drag Radius to see the grid spread out from the boat.
//
// Turning this component off (or Radius 0) sends Radius 0, and the water is untouched.
// Settings live here, on the component, while it is a test. Not in it yet: sonar mode switching
// it on/off, the whirl pulling the grid in.
[ExecuteAlways]
public class RiverSonarGridTest : MonoBehaviour
{
    [Tooltip("The grid circle is centred on this. The level select boat.")]
    [SerializeField] private Transform boat;

    [Tooltip("World units from the boat the grid reaches. 0 = no grid.")]
    [SerializeField, Min(0f)] private float radius = 1f;

    [Tooltip("World units the circle's edge softens over, inside Radius.")]
    [SerializeField, Min(0f)] private float edgeSoftness = 0.2f;

    [Tooltip("World size of one lattice cube. The level select is small: the river is about 0.09 deep.")]
    [SerializeField, Min(0.001f)] private float cellSize = 0.03f;

    [Tooltip("Line half-width as a fraction of a cell.")]
    [SerializeField, Range(0f, 0.5f)] private float lineWidth = 0.04f;

    [Tooltip("Line colour. Alpha = how much the lines show over the water.")]
    [SerializeField] private Color lineColour = Color.white;

    private static readonly int CentreId    = Shader.PropertyToID("_RiverSonarCentre");
    private static readonly int RadiusId    = Shader.PropertyToID("_RiverSonarRadius");
    private static readonly int EdgeId      = Shader.PropertyToID("_RiverSonarEdge");
    private static readonly int CellSizeId  = Shader.PropertyToID("_RiverSonarCellSize");
    private static readonly int LineWidthId = Shader.PropertyToID("_RiverSonarLineWidth");
    private static readonly int ColourId    = Shader.PropertyToID("_RiverSonarColour");

    private void Update()     => Push(boat != null ? radius : 0f);
    private void OnValidate() => Push(boat != null && isActiveAndEnabled ? radius : 0f);
    private void OnDisable()  => Push(0f);

    // TEMP [RiverSonarGrid] debug: what reaches the shader, every 2 s. Remove once the grid shows.
    private double _nextLog;

    private void Push(float r)
    {
        Vector3 c = boat != null ? boat.position : Vector3.zero;
        if (Time.realtimeSinceStartupAsDouble >= _nextLog)
        {
            _nextLog = Time.realtimeSinceStartupAsDouble + 2.0;
            Debug.Log($"[RiverSonarGrid] {name} on:{isActiveAndEnabled} boat:{(boat != null ? boat.name : "NONE")} " +
                      $"centre:{c} radius:{r} cell:{cellSize} line:{lineWidth} colour:{lineColour} " +
                      $"global radius now:{Shader.GetGlobalFloat(RadiusId)}");
        }
        Shader.SetGlobalVector(CentreId,    new Vector4(c.x, c.y, c.z, 0f));
        Shader.SetGlobalFloat (RadiusId,    r);
        Shader.SetGlobalFloat (EdgeId,      edgeSoftness);
        Shader.SetGlobalFloat (CellSizeId,  cellSize);
        Shader.SetGlobalFloat (LineWidthId, lineWidth);
        Shader.SetGlobalColor (ColourId,    lineColour);
    }

}
