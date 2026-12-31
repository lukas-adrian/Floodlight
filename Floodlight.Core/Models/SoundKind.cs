namespace Floodlight.Core.Models;

/// <summary>What a sound is used for. The names are folders in Data/Sounds, too.</summary>
public enum SoundKind
{
    // Only for everybody, clubs do not have their own ones
    Music,
    // Now and then between the other songs in December
    MusicChristmas,
    Whistle,
    // Without files the normal whistle is taken
    WhistleHalfTime,
    WhistleEnd,

    // Runs during the whole match
    Stadium,
    Entrance,
    Chant,
    Goal,
    Chance,
    Anger,
    Victory,
    Defeat
}
