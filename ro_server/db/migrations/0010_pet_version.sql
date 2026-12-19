-- The pet's write version (written for ro_server, no rathena counterpart). Every copy of a pet that is
-- written (an autosave snapshot of its owner, or a save of the pet itself such as going back into its egg)
-- carries the version it had on the owner's map queue; an UPDATE only applies a newer version, so a
-- snapshot taken before the pet went back into its egg cannot mark it hatched again (PetStore.WriteAsync).
ALTER TABLE pet ADD COLUMN version bigint NOT NULL DEFAULT 0;
