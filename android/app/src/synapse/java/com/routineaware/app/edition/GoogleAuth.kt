package com.routineaware.app.edition

import android.content.Context
import androidx.credentials.CredentialManager
import androidx.credentials.CustomCredential
import androidx.credentials.GetCredentialRequest
import androidx.credentials.exceptions.GetCredentialCancellationException
import androidx.credentials.exceptions.GetCredentialException
import androidx.credentials.exceptions.NoCredentialException
import com.google.android.libraries.identity.googleid.GetSignInWithGoogleOption
import com.google.android.libraries.identity.googleid.GoogleIdTokenCredential
import com.routineaware.app.BuildConfig
import java.io.IOException

/**
 * "Continue with Google" on the full build, through Android's Credential Manager. Google's
 * account picker returns an ID token for the project's web OAuth client (google.webClientId in
 * local.properties, the same client Supabase's Google provider uses); Supabase checks it and
 * signs the user in (SupabaseApi.signInWithIdToken). The token carries the SHA-256 of a one-time
 * nonce, so a token caught elsewhere cannot be replayed. Google's own tokens stay with Google
 * Play services; the app keeps only the Supabase session, as with email sign-in.
 */
internal object GoogleAuth {
    val available: Boolean get() = BuildConfig.GOOGLE_WEB_CLIENT_ID.isNotBlank()

    /** The ID token, or null when the user backed out of the picker. [hashedNonce] is hex SHA-256. */
    suspend fun idToken(context: Context, hashedNonce: String): String? {
        val option = GetSignInWithGoogleOption.Builder(BuildConfig.GOOGLE_WEB_CLIENT_ID)
            .setNonce(hashedNonce)
            .build()
        val request = GetCredentialRequest.Builder().addCredentialOption(option).build()
        val credential = try {
            CredentialManager.create(context).getCredential(context, request).credential
        } catch (_: GetCredentialCancellationException) {
            return null
        } catch (_: NoCredentialException) {
            throw IOException("No Google account on this phone")
        } catch (e: GetCredentialException) {
            throw IOException(e.message ?: "Google sign-in failed")
        }
        if (credential !is CustomCredential || credential.type != GoogleIdTokenCredential.TYPE_GOOGLE_ID_TOKEN_CREDENTIAL) {
            throw IOException("Google sign-in returned something unexpected")
        }
        return GoogleIdTokenCredential.createFrom(credential.data).idToken
    }
}
