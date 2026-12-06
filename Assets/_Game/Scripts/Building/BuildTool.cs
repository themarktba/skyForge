namespace SkyForge.Building
{
    public enum BuildTool
    {
        Place,
        Delete,
        Paint,
        Configure, // change a part's settings and keys
        // Move (whole build) arrives later.
    }

    /// <summary>Which way to turn the part being placed (relative to the camera).</summary>
    public enum RotateAxis
    {
        Turn, // around the vertical axis
        Tilt, // tip towards / away from the camera
        Roll, // tip left / right
    }
}
