#nullable enable
using System;
using System.IO;
using System.Linq;
// TMB command labels from Dalamud-VFXEditor. See licenses/VFXEditor.txt.
namespace SaintCoinach.Inspection;

public sealed partial class AssetInspector
{
    static string CommandName(string tag)=>tag switch
    {
        "C002"=>"TMB",
        "C006"=>"Fly Text Settings",
        "C009"=>"Animation (PAP Only)",
        "C010"=>"Animation",
        "C011"=>"Fly Text",
        "C012"=>"VFX",
        "C013"=>"Model Animation",
        "C014"=>"Weapon Position",
        "C015"=>"Weapon Size",
        "C031"=>"Summon Animation",
        "C033"=>"Crafting Delay",
        "C034"=>"Gathering Delay",
        "C042"=>"Footstep",
        "C043"=>"Summon Weapon",
        "C053"=>"Voiceline",
        "C063"=>"Sound",
        "C067"=>"Flinch",
        "C068"=>"Shade Color",
        "C075"=>"Terrain VFX",
        "C088"=>"Animation Blending",
        "C093"=>"Color",
        "C094"=>"Invisibility",
        "C100"=>"Hide Weapon",
        "C107"=>"VFX Trigger",
        "C117"=>"Forced Forward Movement",
        "C118"=>"Disable Physics",
        "C120"=>"Controller Vibration",
        "C124"=>"Targetable",
        "C125"=>"Animation Lock",
        "C131"=>"Animation Canceled by Movement",
        "C136"=>"Local Wind Scale",
        "C139"=>"Forced Movement Cancel",
        "C142"=>"Freeze Position",
        "C143"=>"Fishing Sound",
        "C144"=>"Camera and Nameplate Control",
        "C161"=>"Blink",
        "C168"=>"Forced Camera Control",
        "C173"=>"Async VFX",
        "C174"=>"Object Control",
        "C175"=>"Object Scaling",
        "C176"=>"Forced Vertical Movement",
        "C177"=>"Forced Backwards Movement",
        "C187"=>"Remove AssetNode",
        "C188"=>"Invisibility",
        "C192"=>"Play Shared Group Timeline",
        "C197"=>"Voiceline",
        "C198"=>"Lemure",
        "C199"=>"Freeze Object",
        "C202"=>"Weapon AssetNode Visibility",
        "C203"=>"Object Duplication",
        "C204"=>"Shroud Transform",
        "C207"=>"Lightning",
        "C211"=>"Lock Facing Direction",
        "C212"=>"Attach Weapon",
        "C216"=>"Subtitles",
        "C230"=>"BGM Track",
        "C234"=>"Set Animation State",
        _=>""
    };
}
