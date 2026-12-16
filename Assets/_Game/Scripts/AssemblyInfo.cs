using System.Runtime.CompilerServices;

// Lets the editor tools and unit tests call 'internal' setup methods
// (e.g. PartDefinition.Configure) that the game itself should not use.
[assembly: InternalsVisibleTo("SkyForge.Game.Editor")]
[assembly: InternalsVisibleTo("SkyForge.Tests.EditMode")]
