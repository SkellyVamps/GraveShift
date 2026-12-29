# The Night Clerk: roles for standing. Dry, tired, polite, short. No exclamation marks, no emoji.

clerk-feature-standing = news about standing

# The roles on Discord, such as "Engineering Night Hand". Changing a name here does not rename a role that exists already.
clerk-standing-role-1 = { $department } Newcomer
clerk-standing-role-2 = { $department } Night Hand
clerk-standing-role-3 = { $department } Old Guard
clerk-standing-role-command = { $job }

# What Discord's audit log says when one of these roles changes
clerk-standing-role-given = Earned in the game
clerk-standing-role-taken = Not earned in the game any more, or not linked any more

# To staff, once
clerk-standing-role-fault = I can't give or take a role for standing. The command "/clerk check" says why, and "/clerk roles" makes roles that are gone. After that I look again within the hour.

# At the end of the answer to somebody who links their account during a round
clerk-standing-after-round = The roles for your standing come after the round. I don't comment on a shift that is still running.

# Posts in the channel for standing. A role is shown as a mention, which pings nobody.
clerk-standing-post-rank = { $person } is now { $role }. That took a lot of shifts.
clerk-standing-post-command = { $person } now qualifies as { $role }. The paperwork is in order, the chair may still be taken.
