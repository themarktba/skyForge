namespace SkyForge.Parts
{
    /// <summary>
    /// What a part *does* when the build comes alive in Drive mode.
    /// Most parts are plain structure; special parts get a behaviour added when the vehicle is spawned.
    /// New values must be added at the end (the number is stored in the part asset).
    /// </summary>
    public enum PartFunction
    {
        None = 0,
        Seat = 1,   // the driver's seat: its forward (+Z) is the vehicle's forward
        Wheel = 2,  // rolls around its local X axis (the axle)
        Thruster = 3, // pushes towards its local +Z while its key is held
        Hinge = 4,    // the part on its top face (+Y) swings around the hinge's local X axis
        Motor = 5,    // the part on its top face (+Y) spins around the motor's local Y axis
        Wing = 6,     // a flat plate: pushes back against air (or water) moving through its local Y
        Propeller = 7, // pushes towards its local +Z while its keys are held
        Flap = 8,      // a wing whose back half tilts: pitch / roll / yaw control for planes (and boat rudders)
        Heavy = 9,     // a block whose weight is a setting ("weight", in kg): ballast
        Helium = 10,   // a balloon: pulls up with its "lift" (kg), fading out above its "height"
        Gyro = 11,     // turns its body back to a set tilt (nose up / down, roll), and can be switched on / off
        Rope = 12,     // ties two parts together; fills no grid cells (see RopeData)
        Disconnector = 13, // holds the part on its top face (+Y) until its key is pressed, then lets go
        Piston = 14,       // the part on its top face slides out along its local Y (up to "length") and back
        Spring = 15,       // the part on its top face can squash in / stretch out along its local Y and is pushed back
        WaterPropeller = 16, // like a propeller, but only pushes under water (much harder); A / D angle its push to steer
    }
}
