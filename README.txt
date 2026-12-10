LOOTER LIMITS - a code mod for Meitou (Kenshi)
==============================================

Fewer NPCs pile onto one downed or dead person to loot them.

In the game, only members of the same squad keep off a body someone is already looting. Every other squad nearby can
send someone too, even when the body has already been stripped. In busy places, and with mods that add more looting
squads, ten or more people can end up crowding one fight's aftermath. This mod keeps looting alive but caps the crowd.


HOW MANY
--------
A spot may hold 2 looters plus 1 for each body with something left to take, up to the limit:

  1 body: 3 looters     2 bodies: 4     3 bodies: 5     4 bodies: 6     5 or more: 7

No more than 3 work the same body. Nobody new heads for a body that has nothing left that NPC would take.
NPCs over the limit carry on with what they were doing, and can step in when a place opens up.


SETTINGS (Esc > Settings > Mods > Looter Limits)
------------------------------------------------
  Limit looters              On / Off for the whole mod. (On)
  Most looters in one spot   1 to 20. (7)
  Most looters on one body   1 to 10. (3)
  Spot size in metres        10 to 100. (30)

Changes take effect at once.


GOOD TO KNOW
------------
- Only NPC looting is limited. Your own characters loot as usual and do not count against the limits.
- NPCs already on their way are not called back.
- Unarmed NPCs taking a weapon from a body follow the same limits. Weapons lying on the ground are not affected.
- Guards looking for stolen goods count toward the limits, but are not turned away from a body that looks empty.
- Nothing is saved in your save game, so the mod can be added or removed at any time.
- On the Meitou 0.22.2 nightlies NPCs decide to loot through the game's new AI, and the game itself sends one looter per body
  at a time: from 0.1.1 the limits are checked when a looter actually starts, so they hold there too.


REQUIREMENTS AND INSTALL
------------------------
Meitou 0.17.3 or later. Put the LooterLimits folder in Kenshi\mods and enable Looter Limits in the Meitou launcher (code
mods go last in the list). Works with any data mods.
