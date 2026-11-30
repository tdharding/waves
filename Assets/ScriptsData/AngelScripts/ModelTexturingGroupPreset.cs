using UnityEngine;

// A Model Texturing Tool group's look, saved to reuse on other groups (on this model or another):
// colour, transparency, noise, NomKabar Stone + Scaling, Tiled Texture and the Gradient Outer Lines
// settings. Faces, hand-made gradients and decals stay on each group — they're pinned to its faces.
// Groups stay linked: saving the preset from one group hands its values to every group that uses it.
[CreateAssetMenu(menuName = "Waves/Model Texturing Group Preset", fileName = "ModelTexturingGroupPreset")]
public class ModelTexturingGroupPreset : ScriptableObject
{
    public ModelTexturingData.Fill look = new ModelTexturingData.Fill();
    // Goes up on every save, so linked groups know to take the values again.
    public int version;
}
